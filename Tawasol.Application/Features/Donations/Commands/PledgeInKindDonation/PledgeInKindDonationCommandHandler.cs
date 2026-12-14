using MediatR;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Commands.PledgeInKindDonation;

public class PledgeInKindDonationCommandHandler(
    ICaseRepository caseRepository,
    IInKindDonationRepository inKindDonationRepository,
    // فحص فرادة الكود المرجعي محتاج الجدولين، فبناخد ريبو التبرعات كمان
    IDonationRepository donationRepository,
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<PledgeInKindDonationCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(PledgeInKindDonationCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null) return Result<Guid>.Failure("Case not found.");

        var item = @case.Items.FirstOrDefault(i => i.Id == request.CaseItemId);
        if (item == null) return Result<Guid>.Failure("Item not found in this case.");

        // التعهد على الحالات المنشورة بس
        if (@case.Status != CaseStatus.Published)
            return Result<Guid>.Failure("لا يمكن التعهد إلا على حالة منشورة.");


        if (request.Quantity <= 0)
            return Result<Guid>.Failure("يجب أن تكون كمية التعهد أكبر من الصفر.");

        if (item.Status == CaseItemStatus.Delivered)
            return Result<Guid>.Failure("هذا العنصر تم تسليمه بالكامل للمستفيد بالفعل.");

        // 🚀 التعهد بقى مايحجزش كمية في البند. الكمية بتتحجز في AcceptPledgeCommand
        // بعد قبول الحكيم. عشان كده المتاح للتعهد = المتبقي في البند ناقص
        // التعهدات اللي لسه مستنية القرار، وإلا ممكن نتعهد بأكتر من المطلوب.
        var pledgesOnItem = await inKindDonationRepository.GetByCaseItemIdAsync(item.Id, ct);
        var pendingQuantity = pledgesOnItem
            .Where(d => d.Status == DonationStatus.Pending)
            .Sum(d => d.Quantity);

        var availableToPledge = item.RemainingAmount - pendingQuantity;
        if (request.Quantity > availableToPledge)
            return Result<Guid>.Failure(
                $"الكمية المطلوبة ({request.Quantity}) أكبر من الكمية المتاحة للتعهد ({availableToPledge}).");

        // كود مرجعي للتعهد: المتعهد بيرجع بيه للمنصة يتابع تعهده في «تابع تبرعك»،
        // زي كود التبرع المالي بالظبط.
        var referenceCode = await DonationReferenceCodeFactory.NextInKindAsync(
            donationRepository, inKindDonationRepository, ct);

        var donation = new InKindDonation(
            request.DonorId,
            request.CaseItemId,
            request.Condition,
            request.Quantity,
            request.EvidencePhotoUrl,
            request.IsAnonymous,
            referenceCode
        );

        await inKindDonationRepository.AddAsync(donation, ct);

        // حفظ التغييرات في سياق واحد مجمع (AppDbContext الموحد)
        await unitOfWork.SaveChangesAsync(ct);

        // إشعار فوري وتحديث فوري للموبايل عبر SignalR (صامت وسلس).
        // مع الحدث اسم المتعهد واسم البند والكمية، عشان الشريط الطاير يعرضهم
        // من غير طلب تاني. الاسم الحقيقي بيروح للحكيم وللمتعهد نفسه بس،
        // ومجموعة الحالة بتاخد الاسم البديل لو التعهد مخفي.
        var donor = await userRepository.GetByIdAsync(request.DonorId, ct);

        await caseUpdateService.NotifyPledgeCreatedAsync(
            request.CaseId,
            request.CaseItemId,
            request.DonorId,
            donor?.FullName,
            item.Name,
            request.Quantity,
            request.IsAnonymous);

        return Result<Guid>.Success(donation.Id, "تم تسجيل التعهد، وهو مستني قبول الحكيم.");
    }
}
