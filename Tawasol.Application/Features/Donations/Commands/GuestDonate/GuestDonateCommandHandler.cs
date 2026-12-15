using MediatR;
using Microsoft.AspNetCore.Http;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Security;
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
    ITransferMethodRepository? transferMethodRepository = null)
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
    public const string TransferMethodInvalid = TransferMethodSelection.InvalidError;
    public const string TransferMethodRequired = TransferMethodSelection.RequiredError;

    private const int CodeAttempts = 5;

    public Task<Result<GuestDonationResponseDto>> Handle(GuestDonateCommand request, CancellationToken ct) =>
        HandleCore(request.CaseId, request.Amount, request.Fingerprint, null, request.IdempotencyKey, request.Purpose,
            request.TransferMethodId, ct);

    public Task<Result<GuestDonationResponseDto>> Handle(GuestDonateWithReceiptCommand request, CancellationToken ct) =>
        HandleCore(request.CaseId, request.Amount, request.Fingerprint, request.Receipt, request.IdempotencyKey, request.Purpose,
            request.TransferMethodId, ct);

    private async Task<Result<GuestDonationResponseDto>> HandleCore(
        Guid caseId,
        decimal amount,
        string? fingerprint,
        FileModel? receipt,
        string? clientKey,
        DonationPurpose purpose,
        Guid? transferMethodId,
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
            return Result<GuestDonationResponseDto>.Success(new GuestDonationResponseDto(
                existing.Id, existing.ReferenceCode ?? string.Empty, existing.Status.ToString()));

        if (amount < settings.GuestMinAmount || amount > settings.GuestMaxAmount)
            return Result<GuestDonationResponseDto>.Failure(AmountOutOfRange,
                $"المبلغ لازم يكون بين {settings.GuestMinAmount} و{settings.GuestMaxAmount} جنيه.");

        // الحالة اختيارية: Guid.Empty (اللي الـendpoint بيبعته لما الطلب ييجي من
        // غير caseId) معناها تبرع عام للصندوق العام، مش حالة غلط.
        // ولو الحالة جاية، نفس فحوصات وقواعد المسجل: قفل صف الحالة، فحص
        // المتبقي، وحجز المبلغ تحت المراجعة عشان الهدف مايتعداش.
        Guid? caseIdOrNull = caseId == Guid.Empty ? null : caseId;
        Case? @case = null;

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

                // الحالة اللي اتقفلت أو اكتملت مابتقبلش تبرعات جديدة
                if (@case.Status != CaseStatus.Published)
                {
                    await unitOfWork.RollbackTransactionAsync(ct);
                    return Result<GuestDonationResponseDto>.Failure(CaseNotOpen, "الحالة مقفولة أو اكتملت ومابتقبلش تبرعات.");
                }

                // المتعهد بيه بيتقرأ من التبرعات المعلقة نفسها (مسجل وضيف)،
                // والعمود بيتصلح منها، عشان أي حجز قديم مايضيعش من الحساب.
                var pledged = await donationRepository.SumPendingByCaseAsync(@case.Id, ct);
                @case.SetPledgedAmount(pledged);

                // الحجز نفسه: بيرفض لو المبلغ أكبر من المتبقي (الهدف ناقص
                // المحصّل والمتعهد بيه)، وبيسجل المبلغ متعهد بيه لحد قرار الحكيم.
                try
                {
                    @case.AddPledge(amount);
                }
                catch (DomainException ex)
                {
                    await unitOfWork.RollbackTransactionAsync(ct);
                    return Result<GuestDonationResponseDto>.Failure(AmountExceedsRemaining, ex.Message);
                }
            }

            // سقف يومي لكل جهاز/عنوان: حد للتبرعات الوهمية
            if (!string.IsNullOrEmpty(fingerprint))
            {
                var since = DateTime.UtcNow.AddHours(-24);
                var recent = await donationRepository.CountGuestDonationsAsync(fingerprint, since, ct);

                if (recent >= settings.GuestDailyCap)
                {
                    await unitOfWork.RollbackTransactionAsync(ct);
                    return Result<GuestDonationResponseDto>.Failure(TooMany,
                        "عدد كبير من التبرعات من نفس الجهاز. جرّب تاني بعد شوية.");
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

            // بصمة الجهاز لوحدها: بتفضل مع التبرع عشان صاحبه يلاقيه في «أثري»
            // حتى لو عنوان الشبكة اتغير. مفيش هيدر = مفيش بصمة جهاز.
            var deviceHash = GuestFingerprint.ComputeDevice(
                httpContextAccessor?.HttpContext?.Request.Headers["X-Device-Id"].FirstOrDefault());

            var donation = Donation.CreateGuest(
                amount, @case?.Id, referenceCode, fingerprint, purpose: purpose, guestDeviceHash: deviceHash);

            donation.RecordTransferMethod(transferMethod!);

            donation.SetIdempotencyKey(idempotencyKey);
            if (savedReceipt is not null)
                donation.SetGuestReceipt(savedReceipt.Path, savedReceipt.ContentType, DateTime.UtcNow);

            await donationRepository.AddAsync(donation, ct);
            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);

            // البث بعد الـ commit بس: الحكيم يعرف إن فيه تبرع ضيف مستني مطابقة
            // التحويل (من غير أي بيانات شخصية)
            await caseUpdateService.NotifyDonationPendingCreatedAsync(
                donation.Id, donation.Amount ?? 0, donation.CaseId, donation.DonorId);

            // طابور مراجعة الحكيم: محفوظ وبادج فورًا، وpush مجمّع عند حد أو وقت
            if (reviewQueueNotifier is not null)
                await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

            return Result<GuestDonationResponseDto>.Success(new GuestDonationResponseDto(
                donation.Id,
                donation.ReferenceCode ?? referenceCode,
                donation.Status.ToString()));
        }
        catch (Exception ex) when (idempotencyKey != null && IdempotencyKey.IsUniqueViolation(ex))
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            var winner = await donationRepository.GetByIdempotencyKeyAsync(idempotencyKey, ct);
            if (winner != null)
                return Result<GuestDonationResponseDto>.Success(new GuestDonationResponseDto(
                    winner.Id, winner.ReferenceCode ?? string.Empty, winner.Status.ToString()));
            throw;
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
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
