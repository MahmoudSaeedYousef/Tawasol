using MediatR;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Idempotency;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Common.Uploads;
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
    ITransferMethodRepository? transferMethodRepository = null)
    : IRequestHandler<DonateCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(DonateCommand request, CancellationToken ct)
    {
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
            return Result<Guid>.Success(existing.Id, "تم تسجيل تعهدك، ومستني تأكيد الحكيم.");

        // إيصال التحويل إلزامي مع تعهد الحالة لما الإعداد يتفتح (مقفول دلوقتي
        // عشان النسخ القديمة من الموبايل ماتتكسرش)
        if (request.CaseId.HasValue
            && donationOptions.Value.RequireReceiptForCaseDonation
            && request.Receipt == null)
            return Result<Guid>.Failure("إيصال التحويل مطلوب مع التعهد.");

        // قفل صف الحالة قبل أي قراءة: تعهدين في نفس اللحظة ما يعدّوش هدف الحالة
        await unitOfWork.BeginTransactionAsync(ct);

        Case? @case = null;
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

                // الحالة المستنية تأكيد هوية صاحبها مش ظاهرة، فمفيش تعهد عليها
                if (@case.Status != CaseStatus.Published || @case.IsAwaitingIdentity)
                {
                    await unitOfWork.RollbackTransactionAsync(ct);
                    return Result<Guid>.Failure("لا يمكن التبرع إلا على حالة منشورة.");
                }

                // المتعهد بيه بيتقرأ من التبرعات المعلقة نفسها، والعمود بيتصلح منها،
                // عشان تبرعات اتعملت قبل الميزة ما تضيعش من الحساب
                var pledged = await donationRepository.SumPendingByCaseAsync(@case.Id, ct);
                @case.SetPledgedAmount(pledged);

                // المبلغ بيتسجل متعهد بيه فوراً (مش مستلم)، والحكيم هو اللي بيأكده.
                // التعهد بيرفض لو أكبر من المتبقي، فالهدف مايتعداش.
                @case.AddPledge(request.Amount);
            }

            // الصورة اختيارية: بنحفظ بس لو اتبعتت
            var proofUrl = request.ProofImage == null
                ? null
                : await fileService.SaveFileAsync(request.ProofImage.Stream, request.ProofImage.FileName, "donations", ct);

            var receiptUrl = request.Receipt == null
                ? null
                : await fileService.SaveFileAsync(request.Receipt.Stream, request.Receipt.FileName, "receipts", ct);

            // كود مرجعي لكل تبرع: المتبرع بيرجع بيه للمنصة يتابع تبرعه.
            var referenceCode = await DonationReferenceCodeFactory.NextAsync(donationRepository, ct);

            // الغرض بيتحفظ على التبرع، والخزنة بتتحسب منه وقت الاعتماد
            var donation = new Donation(request.DonorId, request.Amount, proofUrl, request.CaseId,
                isAnonymous: request.IsAnonymous, purpose: request.Purpose,
                referenceCode: referenceCode);

            donation.RecordTransferMethod(transferMethod!);

            // مهلة تأكيد التحويل بتبدأ من لحظة التعهد
            donation.SetIdempotencyKey(idempotencyKey);
            donation.StartConfirmationWindow();

            if (receiptUrl != null)
                donation.SetReceipt(request.DonorId, receiptUrl, request.Receipt!.ContentType, DateTime.UtcNow);

            await donationRepository.AddAsync(donation, ct);
            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);

            // البث بعد الـ commit بس
            // الحكيم يعرف إن فيه تعهد مستني تأكيد التحويل
            await caseUpdateService.NotifyDonationPendingCreatedAsync(
                donation.Id, donation.Amount ?? 0, donation.CaseId, donation.DonorId);

            // طابور مراجعة الحكيم: محفوظ وبادج فورًا، وpush مجمّع عند حد أو وقت
            if (reviewQueueNotifier is not null)
                await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

            // الحالة غطّت هدفها بالتعهدات: بتعلن إنها مستنية تأكيد الحكيم
            if (@case is not null && @case.IsAwaitingConfirmation)
            {
                await caseUpdateService.NotifyCaseAwaitingConfirmationAsync(
                    @case.Id, @case.PledgedAmount, @case.TargetAmount, @case.Title);
            }

            return Result<Guid>.Success(donation.Id, "تم تسجيل تعهدك، ومستني تأكيد الحكيم.");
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
                return Result<Guid>.Success(winner.Id, "تم تسجيل تعهدك، ومستني تأكيد الحكيم.");
            throw;
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
    }
}
