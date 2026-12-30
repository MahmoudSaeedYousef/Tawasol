using MediatR;
using Microsoft.AspNetCore.Http;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Idempotency;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Common.Uploads;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Application.Features.Donations.Commands.GuestDonate;

public class GuestDonateCommandHandler(
    ICaseRepository caseRepository,
    IDonationRepository donationRepository,
    IFileService fileService,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    IOptions<DonationOptions> options,
    // الهيدر X-Device-Id مصدره الطلب نفسه، والكوماند بيفضل زي ما هو
    IHttpContextAccessor? httpContextAccessor = null,
    IReviewQueueNotifier? reviewQueueNotifier = null,
    ITransferMethodRepository? transferMethodRepository = null,
    IDonationQueueRepository? queueRepository = null,
    // بوابة حدود المحاولات: مفتاح القواعد المؤقت واستثناءات
    // التجربة (جهاز/حساب معتمد) بيعدّوا السقف اليومي
    IRateLimitGate? rateLimitGate = null,
    ILogger<GuestDonateCommandHandler>? logger = null)
    : IRequestHandler<GuestDonateCommand, Result<GuestDonationResponseDto>>,
      IRequestHandler<GuestDonateWithReceiptCommand, Result<GuestDonationResponseDto>>
{
    // أكواد الأخطاء اللي الـendpoint بيحوّلها لكود HTTP واضح
    public const string CaseNotFound = "CASE_NOT_FOUND";
    public const string CaseNotOpen = "CASE_NOT_OPEN";
    public const string AmountOutOfRange = "AMOUNT_OUT_OF_RANGE";
    public const string TooMany = "TOO_MANY_GUEST_DONATIONS";
    public const string AmountExceedsRemaining = "AMOUNT_EXCEEDS_REMAINING";
    public const string ReceiptInvalid = "RECEIPT_INVALID";
    public const string ReceiptRequired = "RECEIPT_REQUIRED";
    public const string TransferMethodInvalid = TransferMethodSelection.InvalidError;
    public const string TransferMethodRequired = TransferMethodSelection.RequiredError;

    private const int CodeAttempts = 5;

    public Task<Result<GuestDonationResponseDto>> Handle(GuestDonateCommand request, CancellationToken ct) =>
        HandleCore(request.CaseId, request.Amount, request.Fingerprint, null, request.IdempotencyKey, request.Purpose,
            request.TransferMethodId, request.QueueEntryId, request.AlreadyPaid, request.GuestDeviceHash, ct);

    public Task<Result<GuestDonationResponseDto>> Handle(GuestDonateWithReceiptCommand request, CancellationToken ct) =>
        HandleCore(request.CaseId, request.Amount, request.Fingerprint, request.Receipt, request.IdempotencyKey, request.Purpose,
            request.TransferMethodId, request.QueueEntryId, request.AlreadyPaid, request.GuestDeviceHash, ct);

    private async Task<Result<GuestDonationResponseDto>> HandleCore(
        Guid caseId,
        decimal amount,
        string? fingerprint,
        FileModel? receipt,
        string? clientKey,
        DonationPurpose purpose,
        Guid? transferMethodId,
        Guid? queueEntryId,
        bool alreadyPaid,
        string? guestDeviceHash,
        CancellationToken ct)
    {
        var settings = options.Value;

        // قناة الدفع إجبارية للضيف زي المسجل: من غير قناة مفعّلة الطلب
        // بيترفض قبل أي حاجة، حتى قبل رد منع التكرار.
        var (transferMethod, transferMethodError) = await TransferMethodSelection.ResolveAsync(
            transferMethodRepository, transferMethodId, ct);
        if (transferMethodError is not null)
            return Result<GuestDonationResponseDto>.Failure(
                transferMethodError, TransferMethodSelection.MessageFor(transferMethodError));

        var idempotencyKey = IdempotencyKey.Scope("guest", clientKey);
        if (idempotencyKey != null
            && await donationRepository.GetByIdempotencyKeyAsync(idempotencyKey, ct) is { } existing)
            return Result<GuestDonationResponseDto>.Success(
                await BuildResponseAsync(existing, ct),
                existing.IsSurplusAwaitingDecision
                    ? DonationQueueConversion.SurplusMessage(existing.ReferenceCode, existing.SurplusReason)
                    : DonationQueueConversion.TemporaryPendingMessage);

        // إيصال التحويل إجباري من الأول للضيف زي المسجل بالظبط
        if (receipt is null && settings.RequireReceiptForCaseDonation)
            return Result<GuestDonationResponseDto>.Failure(
                ReceiptRequired, "إيصال التحويل مطلوب مع طلب الدفع.");

        if (amount < settings.GuestMinAmount || amount > settings.GuestMaxAmount)
            return Result<GuestDonationResponseDto>.Failure(AmountOutOfRange,
                $"المبلغ لازم يكون بين {settings.GuestMinAmount} و{settings.GuestMaxAmount} جنيه.");

        // الحالة اختيارية: Guid.Empty (اللي الـendpoint بيبعته لما الطلب ييجي من
        // غير caseId) معناها تبرع عام للصندوق العام، مش حالة غلط.
        // ولو الحالة جاية، نفس فحوصات وقواعد المسجل: قفل صف الحالة، فحص
        // المتبقي والحجوزات الحية، وحجز المبلغ تحت المراجعة.
        Guid? caseIdOrNull = caseId == Guid.Empty ? null : caseId;
        Case? @case = null;
        DonationQueueConversion.Decision? decision = null;
        DonationQueueRules.NormalizeResult? queueAfter = null;
        var pendingBefore = 0m;

        // بصمة الجهاز لوحدها: صاحب حجز الضيف، وبتفضل مع التبرع عشان
        // صاحبه يلاقيه في «أثري» حتى لو عنوان الشبكة اتغير.
        var deviceHash = guestDeviceHash ?? GuestFingerprint.ComputeDevice(
            httpContextAccessor?.HttpContext?.Request.Headers["X-Device-Id"].FirstOrDefault());

        // قفل صف الحالة قبل أي قراءة: تبرعين ضيف في نفس اللحظة ما يعدّوش
        // هدف الحالة، زي مسار المسجل بالحرف.
        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            if (caseIdOrNull.HasValue)
            {
                @case = await caseRepository.GetByIdForUpdateAsync(caseIdOrNull.Value, ct);

                // الحالة المش موجودة أو الموقوفة عن النشر: 404، عشان ما نأكدش وجودها
                if (@case is null || !@case.IsPublished || @case.IsAwaitingIdentity)
                {
                    await unitOfWork.RollbackTransactionAsync(ct);
                    return Result<GuestDonationResponseDto>.Failure(CaseNotFound, "الحالة مش موجودة.");
                }

                // المتعهد بيه بيتقرأ من التبرعات المعلقة نفسها (مسجل وضيف)،
                // والعمود بيتصلح منها، عشان أي حجز قديم مايضيعش من الحساب.
                pendingBefore = await donationRepository.SumPendingByCaseAsync(@case.Id, ct);
                @case.SetPledgedAmount(pendingBefore);

                // قرار الحجز/الفائض: حجز الضيف الصالح بيتحوّل لتعهد في
                // نفس الترانزاكشن، وحجوزات غيره بتخصم من المتاح، ولو
                // حوّل ورفع إيصال والمبلغ راح بيبقى فائض عند الحكيم.
                decision = await DonationQueueConversion.EvaluateAsync(
                    queueRepository, @case, amount, queueEntryId,
                    null, deviceHash, receipt is not null, alreadyPaid,
                    pendingBefore, DateTime.UtcNow, ct);

                if (!decision.Fits && !decision.IsSurplus)
                {
                    await unitOfWork.CommitTransactionAsync(ct);
                    if (decision.Changed)
                        await DonationQueueRules.PublishAsync(caseUpdateService,
                            DonationQueueRules.BuildBroadcast(
                                @case, pendingBefore, decision.LiveEntries, "queue_updated"),
                            decision.NewlyActivated);

                    var errorCode = decision.ErrorCode switch
                    {
                        DonationQueueConversion.AmountExceedsAvailableCode => AmountExceedsRemaining,
                        DonationQueueConversion.CaseCompletedCode
                            when @case.Status != CaseStatus.Published => CaseNotOpen,
                        _ => decision.ErrorCode ?? DonationQueueConversion.NotYourTurnCode
                    };
                    return Result<GuestDonationResponseDto>.Failure(
                        errorCode,
                        decision.ErrorMessage ?? DonationQueueConversion.NotYourTurnMessage);
                }

                if (decision.Fits)
                    @case.AddPledge(amount);
            }
            else if (queueEntryId.HasValue)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<GuestDonationResponseDto>.Failure(
                    DonationQueueConversion.QueueEntryInvalidCode,
                    "مكان الطابور مربوط بحالة معينة، والتبرع العام مالوش طابور.");
            }

            var isSurplus = decision?.IsSurplus == true;

            // سقف يومي لكل جهاز/عنوان: حد للتبرعات الوهمية. كل السجلات
            // بتتحسب زي ما هي (بما فيها الفائض والمعلق والمرفوض)، والحد
            // نفسه ما اتغيرش. الرفض بيطلع معاه وقت الانتظار الحقيقي:
            // لحد ما أقدم سجل محسوب يخرج من نافذة الـ٢٤ ساعة، عشان
            // الموبايل يعرض انتظار صح بدل رقم تقريبي.
            // الاستثناء الوحيد: مفتاح قواعد حد المحاولات المؤقت
            // مقفول عند الحكيم، أو الجهاز/الحساب في قائمة استثناءات
            // التجربة المعتمدة — دول بيعدّوا السقف، وباقي قواعد
            // التبرع (المتبقي والطابور والفائض والقناة) زي ما هي.
            var bypassDailyCap = rateLimitGate is not null
                && rateLimitGate.ShouldBypassDonationLimits(deviceHash, CurrentUserId());
            if (!bypassDailyCap && !string.IsNullOrEmpty(fingerprint))
            {
                var now = DateTime.UtcNow;
                var since = now.AddHours(-24);
                var recent = await donationRepository.CountGuestDonationsAsync(fingerprint, since, ct);

                if (recent >= settings.GuestDailyCap)
                {
                    // لو السجلات أكتر من السقف (سباق طلبات مثلاً)، اللي
                    // لازم يخرج من النافذة هو السجل رقم (recent - cap + 1)
                    // من الأقدم، مش الأقدم نفسه، وإلا الانتظار يبقى أقصر
                    // من الحقيقي والطلب الجاي يترفض تاني.
                    var oldestRelevant = await donationRepository.GetGuestDonationCreatedAtAsync(
                        fingerprint, since, recent - settings.GuestDailyCap, ct);
                    var retryAfterSeconds = GuestDonationRateLimit.DailyRetryAfterSeconds(
                        oldestRelevant, now);

                    await unitOfWork.RollbackTransactionAsync(ct);
                    return Result<GuestDonationResponseDto>.Failure(TooMany,
                        "عدد كبير من التبرعات من نفس الجهاز. جرّب تاني بعد شوية.",
                        retryAfterSeconds);
                }
            }

            // الإيصال (اختياري) بيتحفظ بعد فحص الحجز، عشان طلب مرفوض مايسيبش
            // ملف يتيم، وقبل إنشاء التبرع عشان لو الملف مرفوض مايتسابش تبرع
            // من غير إيصال. نفس خدمة التخزين ونفس مجلد receipts.
            SavedFile? savedReceipt = null;
            if (receipt is not null)
            {
                try
                {
                    // البصمة هي الحكم: النوع والامتداد من محتوى الملف، مش من اسمه
                    // ولا من الـContent-Type (الموبايل بيبعت application/octet-stream).
                    savedReceipt = await fileService.SaveSniffedFileAsync(
                        receipt.Stream, receipt.FileName, "receipts", ct);
                }
                catch (DomainException ex)
                {
                    await unitOfWork.RollbackTransactionAsync(ct);
                    return Result<GuestDonationResponseDto>.Failure(ReceiptInvalid, UploadErrors.ToArabic(ex));
                }
            }

            var referenceCode = await NextFreeReferenceCodeAsync(ct);

            var donation = Donation.CreateGuest(
                amount, isSurplus ? null : @case?.Id, referenceCode, fingerprint,
                purpose: purpose, guestDeviceHash: deviceHash);

            donation.RecordTransferMethod(transferMethod!);

            donation.SetIdempotencyKey(idempotencyKey);

            // مفيش مهلة على المتبرع الضيف: الإيصال إجباري من
            // الأول والقرار عند الحكيم، ومفيش انتهاء تلقائي

            if (savedReceipt is not null)
                donation.SetGuestReceipt(savedReceipt.Path, savedReceipt.ContentType, DateTime.UtcNow);

            if (isSurplus)
                donation.MarkAsSurplus(@case!.Id, decision!.SurplusReason!);

            await donationRepository.AddAsync(donation, ct);
            if (@case is not null && decision is not null)
                queueAfter = DonationQueueConversion.AfterPayment(
                    @case, pendingBefore + (isSurplus ? 0m : amount),
                    decision, donation.Id, DateTime.UtcNow);
            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);
            logger?.LogInformation(
                "تبرع اتسجل {DonationId}: {Amount} جنيه، حالة {CaseId}، ضيف {IsGuest}",
                donation.Id, donation.Amount, donation.CaseId, donation.IsGuestDonation);


            // البث بعد الـ commit بس: الحكيم يعرف إن فيه تبرع ضيف/فائض
            // مستني قراره (من غير أي بيانات شخصية، والفائض من غير caseId)
            await caseUpdateService.NotifyDonationPendingCreatedAsync(
                donation.Id, donation.Amount ?? 0, donation.CaseId, donation.DonorId);

            // طابور مراجعة الحكيم: محفوظ وبادج فورًا، وpush مجمّع عند حد أو وقت
            if (reviewQueueNotifier is not null)
                await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

            if (@case is not null && decision is not null && queueAfter is not null)
            {
                var pendingAfter = pendingBefore + (isSurplus ? 0m : amount);
                var suggested = DonationQueueRules.Remaining(@case, pendingAfter) <= 0
                    ? await caseRepository.GetSuggestedOpenCaseAsync(@case.Id, ct)
                    : null;
                await DonationQueueRules.PublishAsync(caseUpdateService,
                    DonationQueueRules.BuildBroadcast(@case, pendingAfter, queueAfter.Live,
                        isSurplus ? "surplus_registered" : "payment_completed", suggested),
                    queueAfter.NewlyActivated);
            }

            // الحالة غطّت هدفها بتبرع الضيف: بتعلن إنها مستنية تأكيد
            // الحكيم زي مسار المسجل بالضبط، عشان الشاشات تتحدّث لحظيًا
            // لحالة انتظار التأكيد (المبلغ المعلق حاجز الهدف أصلاً).
            if (@case is not null && !isSurplus && @case.IsAwaitingConfirmation)
            {
                await caseUpdateService.NotifyCaseAwaitingConfirmationAsync(
                    @case.Id, @case.PledgedAmount, @case.TargetAmount, @case.Title);
            }

            return Result<GuestDonationResponseDto>.Success(
                BuildResponse(donation, @case?.Title),
                isSurplus
                    ? DonationQueueConversion.SurplusMessage(
                        donation.ReferenceCode ?? referenceCode, decision!.SurplusReason)
                    : @case is not null
                        ? DonationQueueConversion.TemporaryPendingMessage
                        : "تم تسجيل تبرعك، ومستني تأكيد الحكيم.");
        }
        catch (Exception ex) when (idempotencyKey != null && IdempotencyKey.IsUniqueViolation(ex))
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            var winner = await donationRepository.GetByIdempotencyKeyAsync(idempotencyKey, ct);
            if (winner != null)
                return Result<GuestDonationResponseDto>.Success(
                    await BuildResponseAsync(winner, ct),
                    winner.IsSurplusAwaitingDecision
                        ? DonationQueueConversion.SurplusMessage(winner.ReferenceCode, winner.SurplusReason)
                        : DonationQueueConversion.TemporaryPendingMessage);
            throw;
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
    }

    // رد مهيكل واحد لشاشة النجاح/محتاج-اختيار: مبلغ/حالة/غرض/
    // قناة/كود/حالة طلب/متابعة بالكود، سواء اتسجل على الحالة أو
    // اتسجل على المنصة محتاج اختيار الضيف الصريح.
    private static GuestDonationResponseDto BuildResponse(
        Donation donation, string? caseTitle)
    {
        var awaiting = donation.IsSurplusAwaitingDecision;
        return new GuestDonationResponseDto(
            donation.Id,
            donation.ReferenceCode ?? string.Empty,
            donation.Status.ToString(),
            awaiting,
            PaymentCode: donation.ReferenceCode,
            SurplusReason: awaiting ? donation.SurplusReason : null,
            SurplusOptions: awaiting ? DonationQueueConversion.SurplusOptions : null,
            IsTemporaryPendingConfirmation: !awaiting,
            SurplusResolution: donation.IsSurplus
                ? donation.SurplusResolution.ToString() : null,
            SurplusIntendedCaseId: donation.SurplusIntendedCaseId,
            Amount: donation.Amount ?? 0,
            Outcome: DonationQueueConversion.OutcomeFor(donation),
            NeedsDonorChoice: awaiting,
            ReasonCode: awaiting ? donation.SurplusReason : null,
            Purpose: donation.DonationPurpose.ToString(),
            CaseId: donation.CaseId,
            CaseTitle: awaiting ? null : caseTitle,
            SurplusIntendedCaseTitle: awaiting ? caseTitle : null,
            TransferMethodId: donation.TransferMethodId,
            TransferMethodKind: donation.TransferMethodKind,
            TransferMethodNumber: donation.TransferMethodNumber,
            TransferMethodRecipientName: donation.TransferMethodRecipientName,
            TransferMethodPaymentLink: donation.TransferMethodPaymentLink,
            HasReceipt: !string.IsNullOrWhiteSpace(donation.ReceiptUrl),
            CreatedAt: donation.CreatedAt,
            ConfirmDeadline: donation.ConfirmDeadline,
            TrackingCode: donation.ReferenceCode,
            TrackingPath: DonationQueueConversion.TrackingPathFor(
                donation.ReferenceCode));
    }

    private async Task<GuestDonationResponseDto> BuildResponseAsync(
        Donation donation, CancellationToken ct)
    {
        var titleCaseId = donation.IsSurplusAwaitingDecision
            ? donation.SurplusIntendedCaseId
            : donation.CaseId;
        var title = titleCaseId.HasValue
            ? (await caseRepository.GetByIdAsync(titleCaseId.Value, ct))?.Title
            : null;
        return BuildResponse(donation, title);
    }

    // الحساب المسجل لو الطلب جاي بتوكن (مسار الضيف مفتوح، بس
    // صاحب حساب تجربة معتمد يقدر يجرّب منه من غير السقف اليومي)
    private Guid? CurrentUserId()
    {
        var claim = httpContextAccessor?.HttpContext?.User
            .FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var userId) && userId != Guid.Empty
            ? userId
            : null;
    }

    // كود فريد لكل تبرع: بنجرّب كام مرة، والفهرس الفريد على العمود هو الضمان الأخير
    private async Task<string> NextFreeReferenceCodeAsync(CancellationToken ct)
    {
        for (var attempt = 0; attempt < CodeAttempts; attempt++)
        {
            var code = GuestReferenceCode.Generate();

            if (!await donationRepository.ReferenceCodeExistsAsync(code, ct))
                return code;
        }

        return GuestReferenceCode.Generate();
    }
}
