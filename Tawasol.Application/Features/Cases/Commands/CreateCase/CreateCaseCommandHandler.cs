using AutoMapper;
using MediatR;
using Tawasol.Application.Common.Idempotency;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Features.Cases.Commands.CreateCase;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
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

        if (!isHakim && requester.IdentityStatus == UserIdentityStatus.Rejected)
        {
            var reason = string.IsNullOrWhiteSpace(requester.IdentityRejectedReason)
                ? string.Empty
                : $" السبب: {requester.IdentityRejectedReason}";

            return Result<CaseResponseDto>.Failure(IdentityRejected,
                "صورة بطاقتك اترفضت، ارفع صورة تانية الأول." + reason);
        }

        var idempotencyKey = IdempotencyKey.Scope($"case:{request.CreatedBy}", request.IdempotencyKey);
        if (idempotencyKey != null
            && await caseRepository.GetByIdempotencyKeyAsync(idempotencyKey, ct) is { } existingCase)
            return Result<CaseResponseDto>.Success(mapper.Map<CaseResponseDto>(existingCase));

        Location? location = null;
        if (request.Latitude != 0 || request.Longitude != 0)
        {
            location = new Location(request.Latitude, request.Longitude);
        }

        var @case = new Case(
                request.Title,
                request.Description,
                0, // CollectedAmount يبدأ بصفر
                request.TargetAmount,
                request.CaseType,
                request.CreatedBy, 
                location,
                request.ExtraDetails);

        // مكان الحالة (اختياري): مفيش قيمة = مفيش مكان، زي أي حالة قديمة
        @case.SetPlace(request.Governorate, request.Village);
        
        // 1. إضافة البنود العينية بالكميات الجديدة
        foreach (var item in request.CaseItems)
        {
            // 🚀 التعديل الإستراتيجي 2: تمرير الـ item.TargetAmount (الكمية الإلزامية للـ Domain)
            // تأكد إن ميثود AddItem جوه الـ Case Entity مصلحة لتستقبل الـ int وتمرره للـ Constructor
            @case.AddItem(
                name: item.Name, 
                description: "Item Description", 
                type: request.CaseType, 
                targetAmount: item.TargetAmount, // 👈 باصي الكمية هنا بالملي
                estimatedCost: item.EstimatedCost
            );
        }

        // 2. معالجة وحفظ المرفقات والصور
        if (request.Attachments != null && request.Attachments.Any())
        {
            foreach (var file in request.Attachments)
            {
                var relativePath = await fileService.SaveFileAsync(file, "cases");

                @case.AddAttachment(
                    fileName: file.FileName,
                    filePath: relativePath, 
                    fileType: file.ContentType
                );
            }
        }
        
        // صاحب هوية لسه ما اتأكدتش: الحالة بتتحفظ معلّقة (صاحبها والحكيم بس بيشوفوها)
        if (!isHakim && !requester.IsIdentityVerified)
            @case.HoldForIdentity();

        @case.SetIdempotencyKey(idempotencyKey);
        await caseRepository.AddAsync(@case, ct);
        
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (idempotencyKey != null && IdempotencyKey.IsUniqueViolation(ex))
        {
            var winnerCase = await caseRepository.GetByIdempotencyKeyAsync(idempotencyKey, ct);
            if (winnerCase != null)
                return Result<CaseResponseDto>.Success(mapper.Map<CaseResponseDto>(winnerCase));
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
}