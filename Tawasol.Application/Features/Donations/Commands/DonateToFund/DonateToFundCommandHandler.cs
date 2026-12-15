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
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Application.Features.Donations.Commands.DonateToFund;

public class DonateToFundCommandHandler(
    IWalletRepository walletRepository,
    IDonationRepository donationRepository,
    ITransactionRepository transactionRepository,
    IFileService fileService,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    ICaseRepository caseRepository,
    IOptions<DonationOptions> donationOptions,
    IReviewQueueNotifier? reviewQueueNotifier = null,
    ITransferMethodRepository? transferMethodRepository = null)
    : IRequestHandler<DonateToFundCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(DonateToFundCommand request, CancellationToken ct)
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

        // إيصال التحويل إلزامي مع التعهد على حالة لما الإعداد يتفتح
        if (request.CaseId.HasValue
            && donationOptions.Value.RequireReceiptForCaseDonation
            && request.Receipt == null)
            return Result<Guid>.Failure("إيصال التحويل مطلوب مع التعهد.");

        await unitOfWork.BeginTransactionAsync(ct);

        Case? @case = null;
        try
        {
            // التعهد على حالة: لازم تكون منشورة، والمبلغ بيتسجل متعهد بيه فوراً
            if (request.CaseId.HasValue)
            {
                @case = await caseRepository.GetByIdForUpdateAsync(request.CaseId.Value, ct);
                if (@case == null)
                {
                    await unitOfWork.RollbackTransactionAsync(ct);
                    return Result<Guid>.Failure("الحالة غير موجودة.");
                }

                if (@case.Status != CaseStatus.Published)
                {
                    await unitOfWork.RollbackTransactionAsync(ct);
                    return Result<Guid>.Failure("لا يمكن التبرع إلا على حالة منشورة.");
                }

                @case.AddPledge(request.Amount);
            }

            // الخزنة بتتحسب من الغرض ووجود الحالة، مش من العميل
            var category = WalletRouting.For(request.Purpose, request.CaseId.HasValue);
            var wallet = await walletRepository.GetByCategoryAsync(category, ct);

            if (wallet == null)
            {
                wallet = new Wallet(category);
                await walletRepository.AddAsync(wallet, ct);
            }

            // الصورة اختيارية، والإيصال كمان (لو الإعداد مقفول)
            var proofUrl = request.ProofImage == null
                ? null
                : await fileService.SaveFileAsync(request.ProofImage.Stream, request.ProofImage.FileName, "donations", ct);

            var receiptUrl = request.Receipt == null
                ? null
                : await fileService.SaveFileAsync(request.Receipt.Stream, request.Receipt.FileName, "receipts", ct);

            // كود مرجعي لكل تبرع: المتبرع بيرجع بيه للمنصة يتابع تبرعه.
            var referenceCode = await DonationReferenceCodeFactory.NextAsync(donationRepository, ct);

            var donation = Donation.CreateFinancial(request.DonorId, request.Amount, proofUrl,
                caseId: request.CaseId, walletId: wallet.Id,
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
            await caseUpdateService.NotifyFundDonationCreatedAsync(donation.Id, donation.Amount ?? 0, donation.DonorId);

            await caseUpdateService.NotifyDonationPendingCreatedAsync(
                donation.Id, donation.Amount ?? 0, donation.CaseId, donation.DonorId);

            // طابور مراجعة الحكيم: محفوظ وبادج فورًا، وpush مجمّع عند حد أو وقت
            if (reviewQueueNotifier is not null)
                await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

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
