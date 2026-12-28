using AutoMapper;
using MediatR;
using Tawasol.Application.Common.Idempotency;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Uploads;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Features.Cases.Commands.CreateCase;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

public class CreateCaseCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    IMapper mapper,
    IFileService fileService,
    ICaseUpdateService caseUpdateService,
    IUserRepository userRepository,
    IReviewQueueNotifier? reviewQueueNotifier = null)
    : IRequestHandler<CreateCaseCommand, Result<CaseResponseDto>>
{
    // كود خطأ ثابت، عشان الـendpoint يحوّله لـ403 برسالة واضحة للموبايل
    public const string IdentityRejected = "IDENTITY_REJECTED";
    public const string RequesterNotFound = "REQUESTER_NOT_FOUND";

    // حد الحالات المفتوحة اتعدى: الـendpoint بيحوّله 400 بنفس الكود.
    public const string OpenCaseLimit = "OPEN_CASE_LIMIT";
    public const int MaxOpenCases = 3;

    // مفاتيح ExtraDetails اللي بتتشال قبل الحفظ من غير رفض: المحذوفة
    // بقرار 2026-12-16 (مصدر الدخل وحالة السكن) وبيانات التواصل
    // القديمة جوه ExtraDetails (مكانها دلوقتي حقول صريحة محجوبة).
    private static readonly HashSet<string> StrippedExtraKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "incomeSource",
        "housingStatus",
        "beneficiaryContact",
        "beneficiaryAddress",
        "phone",
        "beneficiaryPhone",
        "contactPhone",
        "whatsapp",
        "address"
    };

    public async Task<Result<CaseResponseDto>> Handle(CreateCaseCommand request, CancellationToken ct)
    {
        // بوابة الهوية (B127): الإرسال مسموح لصاحب الهوية اللي لسه ما اتأكدتش،
        // والحالة بتتحفظ معلّقة ومش بتظهر لحد ما الحكيم يوافق على الهوية.
        // المرفوض بس هو اللي صورته اترفضت، ورسالة الرفض فيها السبب.
        // الحكيم مستثنى لأنه هو المراجع نفسه.
        var requester = await userRepository.GetByIdAsync(request.CreatedBy, ct);
        if (requester is null)
            return Result<CaseResponseDto>.Failure(RequesterNotFound, "المستخدم مش موجود.");

        var requesterRoles = await userRepository.GetRolesAsync(request.CreatedBy, ct);
        var isHakim = requesterRoles.Contains(CaseAccess.HakimRole);
        var isResearcher = requesterRoles.Contains(CaseAccess.ResearcherRole);

        // بوابة المرحلة الأولى (مؤقتة، قرار 2026-12-27): الإنشاء
        // لفريق اللجنة بس (باحث/حكيم). أول فحص بعد الأدوار، قبل
        // الهوية والتسجيل وأي حفظ أو رفع ملفات، فالمستخدم العادي
        // والمنتظر بيترفضوا برسالة واضحة من غير ما يتكتب أي حاجة.
        // التفاصيل وطريقة الفتح لاحقاً في PhaseOneCaseCreationPolicy.
        if (PhaseOneCaseCreationPolicy.Block(requesterRoles) is { } phaseOneBlock)
        {
            return Result<CaseResponseDto>.Failure(
                phaseOneBlock.Code, phaseOneBlock.Message);
        }

        if (!isHakim && requester.IdentityStatus == UserIdentityStatus.Rejected)
        {
            var reason = string.IsNullOrWhiteSpace(requester.IdentityRejectedReason)
                ? string.Empty
                : $" السبب: {requester.IdentityRejectedReason}";

            return Result<CaseResponseDto>.Failure(IdentityRejected,
                "صورة بطاقتك اترفضت، ارفع صورة تانية الأول." + reason);
        }

        // بوابة موافقة التسجيل: المنتظر لا ينشئ حالة لحد موافقة
        // الحكيم (الحكيم نفسه مستثنى لأنه المراجع).
        if (!isHakim && RegistrationGate.Block(requester) is { } registrationBlock)
        {
            return Result<CaseResponseDto>.Failure(
                registrationBlock.Code, registrationBlock.Message);
        }

        // إعادة الإرسال بنفس المفتاح بترجع الحالة الأصلية قبل أي حد:
        // المحاولة المعادة مش حالة جديدة ومش بتتحسب على صاحبها.
        var idempotencyKey = IdempotencyKey.Scope($"case:{request.CreatedBy}", request.IdempotencyKey);
        if (idempotencyKey != null
            && await caseRepository.GetByIdempotencyKeyAsync(idempotencyKey, ct) is { } existingCase)
            return Result<CaseResponseDto>.Success(mapper.Map<CaseResponseDto>(existingCase));

        // حد الحالات المفتوحة (قرار 2026-12-16): أقصى 3 حالات مفتوحة
        // للمستخدم العادي. المفتوحة = مراجعة/بحث/منشورة (CaseAccess
        // .OpenStatuses)، والمكتملة والمرفوضة برّه. الحكيم والباحث
        // مستثنيان: بينشئوا حالات نيابة عن اللجنة/القرية كشغلهم،
        // والحد معمول ضد إغراق الطابور من حساب عادي.
        if (!isHakim && !isResearcher
            && await caseRepository.CountOpenByCreatorAsync(request.CreatedBy, ct) >= MaxOpenCases)
        {
            return Result<CaseResponseDto>.Failure(OpenCaseLimit,
                $"عندك {MaxOpenCases} حالات مفتوحة بالفعل. استنى واحدة تتحسم (تتكمل أو تترفض) قبل ما تقدم حالة جديدة.");
        }

        Location? location = null;
        if (request.Latitude != 0 || request.Longitude != 0)
        {
            location = new Location(request.Latitude, request.Longitude);
        }

        var @case = new Case(
                request.Title.Trim(),
                request.Description.Trim(),
                0, // CollectedAmount يبدأ بصفر
                request.TargetAmount,
                request.CaseType,
                request.CreatedBy,
                location,
                CleanExtraDetails(request.ExtraDetails),
                request.BeneficiaryContact,
                request.BeneficiaryAddress,
                request.ConsentAcknowledged);

        // مكان الحالة (اختياري): مفيش قيمة = مفيش مكان، زي أي حالة قديمة
        @case.SetPlace(request.Governorate, request.Village);

        // 1. إضافة البنود العينية بالكميات الجديدة
        foreach (var item in request.CaseItems)
        {
            @case.AddItem(
                name: item.Name.Trim(),
                description: "Item Description",
                type: request.CaseType,
                targetAmount: item.TargetAmount,
                estimatedCost: item.EstimatedCost
            );
        }

        // 2. المرفقات مصنّفة: صور عرض ومستندات إثبات منفصلة. النوع
        // والامتداد من محتوى الملف نفسه (SaveSniffedFileAsync)، مش من
        // اسم أو Content-Type العميل. أي فشل بعد كتابة ملف بيمسح اللي
        // اتكتب قبله، فمفيش ملفات يتيمة على الديسك.
        var savedPaths = new List<string>();
        try
        {
            foreach (var (file, kind) in ClassifiedFiles(request))
            {
                if (file.Length == 0 || string.IsNullOrWhiteSpace(file.FileName))
                    throw new DomainException("فيه ملف فارغ في المرفقات؛ ارفع ملف سليم أو شيله.");

                await using var stream = file.OpenReadStream();
                var saved = await fileService.SaveSniffedFileAsync(stream, file.FileName, "cases", ct);
                savedPaths.Add(saved.Path);

                // صورة العرض لازم تكون صورة فعلاً: PDF في displayImages
                // مرفوض بدل ما يبقى «صورة» عامة مش صورة.
                if (kind == CaseAttachmentKind.Display
                    && !saved.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                {
                    throw new DomainException(
                        "صور العرض لازم تكون صور (JPG أو PNG). المستندات مكانها evidenceDocuments.");
                }

                @case.AddAttachment(
                    fileName: file.FileName,
                    filePath: saved.Path,
                    fileType: saved.ContentType,
                    kind: kind
                );
            }

            // صاحب هوية لسه ما اتأكدتش: الحالة بتتحفظ معلّقة (صاحبها والحكيم بس بيشوفوها)
            if (!isHakim && !requester.IsIdentityVerified)
                @case.HoldForIdentity();

            @case.SetIdempotencyKey(idempotencyKey);
            await caseRepository.AddAsync(@case, ct);
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (idempotencyKey != null && IdempotencyKey.IsUniqueViolation(ex))
        {
            // سباق إعادة إرسال: اللي كسب اتحفظ، وملفات الخسران يتيمة فتتمسح
            DeleteSavedFiles(savedPaths);
            var winnerCase = await caseRepository.GetByIdempotencyKeyAsync(idempotencyKey, ct);
            if (winnerCase != null)
                return Result<CaseResponseDto>.Success(mapper.Map<CaseResponseDto>(winnerCase));
            throw;
        }
        catch (DomainException ex)
        {
            // رفض ملف أو قاعدة عمل بعد كتابة: تنظيف اليتيم، والرسالة
            // العربية بتطلع 400 من الـmiddleware.
            DeleteSavedFiles(savedPaths);
            throw new DomainException(UploadErrors.ToArabic(ex));
        }
        catch
        {
            DeleteSavedFiles(savedPaths);
            throw;
        }

        // بث بعد الحفظ فقط
        await caseUpdateService.NotifyCaseCreatedAsync(
            @case.Id, @case.Title, @case.Status.ToString(), @case.CaseType.ToString(), @case.CreatedBy);

        // حالة جديدة في طابور الحكيم (أو هوية صاحبها لو معلّقة عليها):
        // محفوظ وبادج فورًا، وpush مجمّع عند حد أو وقت
        if (reviewQueueNotifier is not null)
            await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

        var response = mapper.Map<CaseResponseDto>(@case);
        return Result<CaseResponseDto>.Success(response);
    }

    // ملفات الطلب بتصنيفها: الصريحة زي ما هي، والاسم القديم
    // attachments بالحذر حسب النوع (طبية/غارمات مستندات، غيرها عرض).
    private static IEnumerable<(Microsoft.AspNetCore.Http.IFormFile File, CaseAttachmentKind Kind)>
        ClassifiedFiles(CreateCaseCommand request)
    {
        foreach (var file in request.DisplayImages ?? [])
            yield return (file, CaseAttachmentKind.Display);

        foreach (var file in request.EvidenceDocuments ?? [])
            yield return (file, CaseAttachmentKind.Evidence);

        var legacyKind = request.CaseType is CaseItemType.HospitalityType or CaseItemType.DebtType
            ? CaseAttachmentKind.Evidence
            : CaseAttachmentKind.Display;
        foreach (var file in request.Attachments ?? [])
            yield return (file, legacyKind);
    }

    // ExtraDetails قبل الحفظ: المحذوف/القديم يتشال، والقيم الفاضية
    // تتشال، والباقي يتقصّى من المسافات.
    private static Dictionary<string, string> CleanExtraDetails(Dictionary<string, string> details) =>
        details
            .Where(pair => !StrippedExtraKeys.Contains(pair.Key)
                && !string.IsNullOrWhiteSpace(pair.Value))
            .ToDictionary(pair => pair.Key, pair => pair.Value.Trim());

    private void DeleteSavedFiles(List<string> savedPaths)
    {
        foreach (var path in savedPaths)
        {
            try
            {
                fileService.DeleteFile(path);
            }
            catch
            {
                // التنظيف أحسن جهد: فشله ما يخبيش خطأ الإنشاء الأصلي
            }
        }
    }
}
