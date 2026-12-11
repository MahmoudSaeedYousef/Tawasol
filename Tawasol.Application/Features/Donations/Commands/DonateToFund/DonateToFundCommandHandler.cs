using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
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
    ICaseRepository caseRepository)
    : IRequestHandler<DonateToFundCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(DonateToFundCommand request, CancellationToken ct)
    {
        // 0. لو التبرع مربوط بحالة، لازم تكون منشورة
        if (request.CaseId.HasValue)
        {
            var @case = await caseRepository.GetByIdAsync(request.CaseId.Value, ct);
            if (@case == null) return Result<Guid>.Failure("Case not found.");
            if (@case.Status != CaseStatus.Published)
                return Result<Guid>.Failure("لا يمكن التبرع إلا على حالة منشورة.");

            // نفس قاعدة التبرع العادي: طلب معلق واحد بس لكل حالة.
            // التبرع للصندوق من غير حالة (CaseId = null) مش داخل في الفحص.
            if (await donationRepository.HasPendingDonationOnCaseAsync(request.DonorId, request.CaseId.Value, ct))
                return Result<Guid>.Failure(
                    "عندك تبرع على الحالة دي لسه تحت المراجعة. استنى لحد ما يتم تأكيده أو رفضه قبل ما تبعت تبرع جديد.");
        }

        // 1. الخزنة بتتحسب من الغرض ووجود الحالة، مش من العميل
        var category = WalletRouting.For(request.Purpose, request.CaseId.HasValue);
        var wallet = await walletRepository.GetByCategoryAsync(category, ct);

        // 2. لو مش موجودة.. نكريتها ونعمل لها Add لأول مرة فقط
        if (wallet == null)
        {
            wallet = new Wallet(category);
            await walletRepository.AddAsync(wallet, ct); // 👈 الـ Add هنا مكانها الصح والصريح
        }

        // 3. حفظ ملف الإثبات لو اتبعت (اختياري)
        var proofUrl = request.ProofImage == null
            ? null
            : await fileService.SaveFileAsync(request.ProofImage.Stream, request.ProofImage.FileName, "donations", ct);
    
        // 4. بناء الـ Donation Entity
        var donation = Donation.CreateFinancial(request.DonorId, request.Amount, proofUrl,caseId:request.CaseId, walletId: wallet.Id,
            isAnonymous: request.IsAnonymous, purpose: request.Purpose);
    
        // 5. 🚨 الحتة اللي كانت ناقصة: لازم تعمل Add للـ Donation الجديدة جوة الـ DB
        // تأكد إن عندك IDonationRepository محقون، أو ضيف الـ Donation علطول لو الـ Repository بيدعمها
        await donationRepository.AddAsync(donation, ct); 
        
        // var transaction = new Transaction(request.DonorId, request.Amount, proofUrl, "REFERENCENUMBER",caseId:request.CaseId);
        // await transactionRepository.AddAsync(transaction, ct); 
        //
        // 6. حفظ التغييرات (هيسيف الـ Donation والـ Wallet الجديدة لو اتكريتت)
        await unitOfWork.SaveChangesAsync(ct);

        await caseUpdateService.NotifyFundDonationCreatedAsync(donation.Id, donation.Amount ?? 0, donation.DonorId);

        // نفس الإشعار للحكيم: التبرع للصندوق كمان بيتنشر للحكيم عشان يتراجع
        await caseUpdateService.NotifyDonationPendingCreatedAsync(
            donation.Id, donation.Amount ?? 0, donation.CaseId, donation.DonorId);
    
        return Result<Guid>.Success(donation.Id, "Fund donation submitted for verification.");
    }
}
