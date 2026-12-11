using AutoMapper;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Queries.GetMyPledges;

public class GetMyPledgesQueryHandler(IMapper mapper,
    IInKindDonationRepository inKindDonationRepository,
    ICaseRepository caseRepository,
    ICaseItemRepository caseItemRepository
    )
    : IRequestHandler<GetMyPledgesQuery, Result<List<MyPledgeDto>>>
{
    // public async Task<Result<List<MyPledgeDto>>> Handle(GetMyPledgesQuery request, CancellationToken ct)
    // {
    //     // 1. جلب التعهدات العينية العارية من الداتابيز
    //     var pledges = await inKindDonationRepository.GetByDonorIdAsync(request.UserId, ct);
    //     var pledgeDtos = new List<MyPledgeDto>();
    //
    //     // 2. سد الفجوة المعمارية بين الـ Entity والـ DTO يدوياً وبذكاء
    //     foreach (var pledge in pledges)
    //     {
    //         string itemName = "عنصر غير معروف";
    //         string caseTitle = "حالة غير معروفة";
    //         decimal collectedAmount = 0;
    //         Guid caseId = Guid.Empty;
    //
    //         // جلب اسم العنصر وبيانات الحالة بتاعته
    //         var caseItem = await caseItemRepository.GetByIdAsync(pledge.CaseItemId, ct);
    //         if (caseItem != null)
    //         {
    //             itemName = caseItem.Name;
    //         
    //             var @case = await caseRepository.GetByIdAsync(caseItem.CaseId, ct);
    //             if (@case != null)
    //             {
    //                 caseTitle = @case.Title;
    //                 caseId = @case.Id;
    //                 collectedAmount = @case.CollectedAmount;
    //             }
    //         }
    //
    //         // بناء الـ DTO شعرة بشعرة بالتطابق مع الفرونت إند
    //         pledgeDtos.Add(new MyPledgeDto
    //         {
    //             Id = pledge.Id,
    //             CaseId = caseId,
    //             CaseItemId =  pledge.CaseItemId,
    //             Amount = collectedAmount,
    //             CaseTitle = caseTitle,
    //             ItemName = itemName,
    //             Quantity = pledge.Quantity,
    //             Status = pledge.Status.ToString(), // تحويل الـ Enum لـ String صريح للموبايل
    //             CreatedAt = pledge.CreatedAt
    //         });
    //     }
    //
    //     return Result<List<MyPledgeDto>>.Success(pledgeDtos);
    // }
    public async Task<Result<List<MyPledgeDto>>> Handle(GetMyPledgesQuery request, CancellationToken ct)
    {
        // 1. الأساس: جلب التعهدات العينية الخاصة باليوزر ده مباشرة من جدول InKindDonations
        var inKindDonations = await inKindDonationRepository.GetByDonorIdAsync(request.UserId, ct);
        var pledgeDtos = new List<MyPledgeDto>();

        // 2. التحرك العكسي لجلب أسماء العناصر والعناوين
        foreach (var donation in inKindDonations)
        {
            string itemName = "عنصر عيني";
            string caseTitle = "حالة عامة";
            Guid caseId = Guid.Empty;

            // سحب العنصر من جدول CaseItems بناءً على الـ CaseItemId المربوط بالتبرع
            var caseItem = await caseItemRepository.GetByIdAsync(donation.CaseItemId, ct);
            if (caseItem != null)
            {
                itemName = caseItem.Name; // اسم العنصر المتبرع بيه فعلياً
            
                // سحب الحالة لمعرفة العنوان والـ ID
                var @case = await caseRepository.GetByIdAsync(caseItem.CaseId, ct);
                if (@case != null)
                {
                    caseTitle = @case.Title;
                    caseId = @case.Id;
                }
            }

            // 3. بناء الـ DTO بحالة التعهد الحقيقية من الـ Donation نفسه
            pledgeDtos.Add(new MyPledgeDto
            {
                Id = donation.Id,
                CaseId = caseId,
                CaseItemId = donation.CaseItemId, // ⚡ راجع للموبايل عشان اللوجيك
                CaseTitle = caseTitle,
                ItemName = itemName,
                Quantity = donation.Quantity, // ⚡ الكمية المتبرع بيها في هذا التعهد
            
                // 🔥 هنا السر: قراءة حالة التعهد الفعلي (Pending = 0, Verified = 1, Delivered = 2, Rejected = 3)
                Status = donation.Status.ToString(), 
            
                Amount = null, // لأنها مساهمة عينية
                CreatedAt = donation.CreatedAt,

                // ميعاد تأكيد التعهد والوقت الباقي (48 ساعة من الإنشاء)،
                // وبيتعرضوا لو التعهد لسه Pending بس
                ConfirmDeadline = donation.PendingConfirmationDeadline,
                HoursLeftToConfirm = donation.PendingHoursLeftToConfirm(DateTime.UtcNow),

                // سبب الرفض بيظهر لو التعهد مرفوض بس
                RejectionReason = donation.RejectionReasonForDonor,

                // إثبات التعهد: المطلوب والميعاد والصورة
                RequiresProof = donation.RequiresProof,
                ProofDeadline = donation.ProofDeadline,
                ProofSubmitted = donation.ProofSubmitted,
                ProofPhotoUrl = donation.ProofPhotoUrl
            });
        }

        return Result<List<MyPledgeDto>>.Success(pledgeDtos);
    }
}