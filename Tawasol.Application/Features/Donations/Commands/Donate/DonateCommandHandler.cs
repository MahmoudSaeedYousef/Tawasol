using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Idempotency;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Common.Uploads;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Commands.Donate;

public class DonateCommandHandler(
    IDonationRepository donationRepository,
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    IFileService fileService,
    ICaseUpdateService caseUpdateService,
    IOptions<DonationOptions> donationOptions,
    IReviewQueueNotifier? reviewQueueNotifier = null,
    ITransferMethodRepository? transferMethodRepository = null,
    IDonationQueueRepository? queueRepository = null,
    IUserRepository? userRepository = null,
    ILogger<DonateCommandHandler>? logger = null)
    : IRequestHandler<DonateCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(DonateCommand request, CancellationToken ct)
    {
        // بوابة موافقة التسجيل: المنتظر يتبرع كضيف بس، والتبرع
        // المالي المسجل مقفول لحد موافقة الحكيم
        if (userRepository is not null)
        {
            var donor = await userRepository.GetByIdAsync(request.DonorId, ct);
            if (RegistrationGate.Block(donor) is { } registrationBlock)
                return Result<Guid>.Failure(registrationBlock.Code, registrationBlock.Message);
        }

        // قناة الدفع إجبارية: من غير قناة مفعّلة الطلب بيترفض قبل أي حاجة،
        // حتى قبل رد منع التكرار، عشان مفيش مسار يعدي من غير قناة.
        var (transferMethod, transferMethodError) = await TransferMethodSelection.ResolveAsync(
            transferMethodRepository, request.TransferMethodId, ct);
        if (transferMethodError is not null)
            return Result<Guid>.Failure(
                transferMethodError, TransferMethodSelection.MessageFor(transferMethodError));

        var idempotencyKey = IdempotencyKey.Scope($"donate:{request.DonorId}", request.IdempotencyKey);
        if (idempotencyKey != null
            && await donationRepository.GetByIdempotencyKeyAsync(idempotencyKey, ct) is { } existing)
            return await ConfirmationAsync(existing, ct);

        // إيصال التحويل إجباري من الأول في كل طلب دفع مالي
        if (donationOptions.Value.RequireReceiptForCaseDonation
            && request.Receipt == null)
            return Result<Guid>.Failure(
                "RECEIPT_REQUIRED", "إيصال التحويل مطلوب مع طلب الدفع.");

        // قفل صف الحالة قبل أي قراءة: تعهدين في نفس اللحظة ما يعدّوش هدف الحالة
        await unitOfWork.BeginTransactionAsync(ct);

        Case? @case = null;
        DonationQueueConversion.Decision? decision = null;
        DonationQueueRules.NormalizeResult? queueAfter = null;
        var pendingBefore = 0m;
        try
        {
            if (request.CaseId.HasValue)
            {
                @case = await caseRepository.GetByIdForUpdateAsync(request.CaseId.Value, ct);
                if (@case == null)
                {
                    await unitOfWork.RollbackTransactionAsync(ct);
                    return Result<Guid>.Failure("الحالة غير موجودة.");
                }

                // الحالة المستنية تأكيد هوية صاحبها أو الموقوفة عن النشر
                // مش ظاهرة، فمفيش تعهد ولا فائض عليها
                if (@case.IsAwaitingIdentity || !@case.IsPublished)
                {
                    await unitOfWork.RollbackTransactionAsync(ct);
                    return Result<Guid>.Failure("لا يمكن التبرع إلا على حالة منشورة.");
                }

                // المتعهد بيه بيتقرأ من التبرعات المعلقة نفسها، والعمود بيتصلح منها،
                // عشان تبرعات اتعملت قبل الميزة ما تضيعش من الحساب
                pendingBefore = await donationRepository.SumPendingByCaseAsync(@case.Id, ct);
                @case.SetPledgedAmount(pendingBefore);

                // الطابور بيتحسم هنا: اللي عليه الدور بس يدفع، من غير فجوة.
                // لو حوّل فعلاً ورفع إيصال والمبلغ ما عادش متاح، الطلب
                // بيبقى فائض مستني قرار الحكيم بدل ما يترفض ويضيع.
                decision = await DonationQueueConversion.EvaluateAsync(
                    queueRepository, @case, request.Amount, request.QueueEntryId,
                    request.DonorId, null, request.Receipt is not null, request.AlreadyPaid,
                    pendingBefore, DateTime.UtcNow, ct);

                if (!decision.Fits && !decision.IsSurplus)
                {
                    await unitOfWork.CommitTransactionAsync(ct);
                    if (decision.Changed)
                        await DonationQueueRules.PublishAsync(caseUpdateService,
                            DonationQueueRules.BuildBroadcast(
                                @case, pendingBefore, decision.LiveEntries, "queue_updated"),
                            decision.NewlyActivated);

                    return Result<Guid>.Failure(
                        decision.ErrorCode ?? DonationQueueConversion.NotYourTurnCode,
                        decision.ErrorMessage ?? DonationQueueConversion.NotYourTurnMessage);
                }

                if (decision.Fits)
                {
                    // المبلغ بيتسجل متعهد بيه فوراً (مش مستلم)، والحكيم هو اللي بيأكده.
                    @case.AddPledge(request.Amount);
                }
            }
            else if (request.QueueEntryId.HasValue)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<Guid>.Failure(
                    DonationQueueConversion.QueueEntryInvalidCode,
                    "مكان الطابور مربوط بحالة معينة، والتبرع العام مالوش طابور.");
            }

            var isSurplus = decision?.IsSurplus == true;

            // الصورة اختيارية: بنحفظ بس لو اتبعتت
            var proofUrl = request.ProofImage == null
                ? null
                : await fileService.SaveFileAsync(request.ProofImage.Stream, request.ProofImage.FileName, "donations", ct);

            var receiptUrl = request.Receipt == null
                ? null
                : await fileService.SaveFileAsync(request.Receipt.Stream, request.Receipt.FileName, "receipts", ct);

            // كود مرجعي لكل تبرع: المتبرع بيرجع بيه للمنصة يتابع تبرعه.
            var referenceCode = await DonationReferenceCodeFactory.NextAsync(donationRepository, ct);

            // الغرض بيتحفظ على التبرع، والخزنة بتتحسب منه وقت الاعتماد.
            // الفائض من غير CaseId عشان ما يدخلش في متبقي الحالة.
            var donation = new Donation(request.DonorId, request.Amount, proofUrl,
                isSurplus ? null : request.CaseId,
                isAnonymous: request.IsAnonymous, purpose: request.Purpose,
                referenceCode: referenceCode);

            donation.RecordTransferMethod(transferMethod!);

            donation.SetIdempotencyKey(idempotencyKey);

            // مفيش مهلة على المتبرع: الإيصال إجباري من الأول
            // والقرار عند الحكيم (موافقة/رفض بسبب/تعليق)

            if (receiptUrl != null)
                donation.SetReceipt(request.DonorId, receiptUrl, request.Receipt!.ContentType, DateTime.UtcNow);

            if (isSurplus)
                donation.MarkAsSurplus(@case!.Id, decision!.SurplusReason!);

            await donationRepository.AddAsync(donation, ct);

            // الحجز بيتحوّل في نفس الترانزاكشن: مفيش لحظة المبلغ فيها
            // متاح لغيره ولا لحظة بيتحسب فيها مرتين.
            if (@case is not null && decision is not null)
                queueAfter = DonationQueueConversion.AfterPayment(
                    @case, pendingBefore + (isSurplus ? 0m : request.Amount),
                    decision, donation.Id, DateTime.UtcNow);

            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);
            logger?.LogInformation(
                "تبرع اتسجل {DonationId}: {Amount} جنيه، حالة {CaseId}، ضيف {IsGuest}",
                donation.Id, donation.Amount, donation.CaseId, donation.IsGuestDonation);


            // البث بعد الـ commit بس
            // الحكيم يعرف إن فيه تعهد/فائض مستني قراره. الفائض من غير
            // caseId في الحدث عشان ما يوصلش لمجموعة الحالة.
            await caseUpdateService.NotifyDonationPendingCreatedAsync(
                donation.Id, donation.Amount ?? 0, donation.CaseId, donation.DonorId);

            // طابور مراجعة الحكيم: محفوظ وبادج فورًا، وpush مجمّع عند حد أو وقت
            if (reviewQueueNotifier is not null)
                await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

            if (@case is not null && decision is not null && queueAfter is not null)
            {
                var pendingAfter = pendingBefore + (isSurplus ? 0m : request.Amount);
                var suggested = DonationQueueRules.Remaining(@case, pendingAfter) <= 0
                    ? await caseRepository.GetSuggestedOpenCaseAsync(@case.Id, ct)
                    : null;
                await DonationQueueRules.PublishAsync(caseUpdateService,
                    DonationQueueRules.BuildBroadcast(@case, pendingAfter, queueAfter.Live,
                        isSurplus ? "surplus_registered" : "payment_completed", suggested),
                    queueAfter.NewlyActivated);
            }

            // الحالة غطّت هدفها بالتعهدات: بتعلن إنها مستنية تأكيد الحكيم
            if (@case is not null && !isSurplus && @case.IsAwaitingConfirmation)
            {
                await caseUpdateService.NotifyCaseAwaitingConfirmationAsync(
                    @case.Id, @case.PledgedAmount, @case.TargetAmount, @case.Title);
            }

            return Confirmation(donation, @case?.Title, isSurplus
                ? DonationQueueConversion.SurplusMessage(referenceCode, decision!.SurplusReason)
                : @case is not null
                    ? DonationQueueConversion.TemporaryPendingMessage
                    : "تم تسجيل تعهدك، ومستني تأكيد الحكيم.");
        }
        catch (DomainException ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<Guid>.Failure(UploadErrors.ToArabic(ex));
        }
        catch (Exception ex) when (idempotencyKey != null && IdempotencyKey.IsUniqueViolation(ex))
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            var winner = await donationRepository.GetByIdempotencyKeyAsync(idempotencyKey, ct);
            if (winner != null)
                return await ConfirmationAsync(winner, ct);
            throw;
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
    }

    // رد التأكيد المهيكل: Data معرّف التبرع زي ما هو، وبيانات
    // شاشة النجاح/محتاج-اختيار جنبه (مبلغ/حالة/غرض/قناة/كود/
    // متابعة). إعادة نفس الطلب بمفتاح منع التكرار بترجع نفس
    // الحقيقة بنفس الكود، مش طلب جديد ولا رسالة تعهد عادية.
    private static DonationConfirmationResult Confirmation(
        Donation donation, string? caseTitle = null, string? message = null)
    {
        var awaiting = donation.IsSurplusAwaitingDecision;
        return DonationConfirmationResult.Confirmed(
            donation.Id,
            message ?? (awaiting
                ? DonationQueueConversion.SurplusMessage(
                    donation.ReferenceCode, donation.SurplusReason)
                : "تم تسجيل تعهدك، ومستني تأكيد الحكيم."),
            awaiting,
            donation.ReferenceCode,
            awaiting ? donation.SurplusReason : null,
            awaiting ? DonationQueueConversion.SurplusOptions : null,
            donation.IsSurplus ? donation.SurplusResolution.ToString() : null,
            donation.SurplusIntendedCaseId,
            donation.CaseId,
            !awaiting)
            .WithPaymentDetails(
                donation,
                DonationQueueConversion.OutcomeFor(donation),
                awaiting ? null : caseTitle,
                awaiting ? caseTitle : null);
    }

    // إعادة إرسال بنفس مفتاح منع التكرار: العناوين بتتقرأ من
    // الحالة المسجلة/المقصودة عشان الرد يفضل كامل زي أول مرة.
    private async Task<DonationConfirmationResult> ConfirmationAsync(
        Donation donation, CancellationToken ct)
    {
        var titleCaseId = donation.IsSurplusAwaitingDecision
            ? donation.SurplusIntendedCaseId
            : donation.CaseId;
        var title = titleCaseId.HasValue
            ? (await caseRepository.GetByIdAsync(titleCaseId.Value, ct))?.Title
            : null;
        return Confirmation(donation, title);
    }
}
