using MediatR;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Application.Features.Donations.Commands.GuestDonate;

public class GuestDonateCommandHandler(
    ICaseRepository caseRepository,
    IDonationRepository donationRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    IOptions<DonationOptions> options)
    : IRequestHandler<GuestDonateCommand, Result<GuestDonationResponseDto>>
{
    // أكواد الأخطاء اللي الـendpoint بيحوّلها لكود HTTP واضح
    public const string CaseNotFound = "CASE_NOT_FOUND";
    public const string CaseNotOpen = "CASE_NOT_OPEN";
    public const string AmountOutOfRange = "AMOUNT_OUT_OF_RANGE";
    public const string TooMany = "TOO_MANY_GUEST_DONATIONS";

    private const int CodeAttempts = 5;

    public async Task<Result<GuestDonationResponseDto>> Handle(GuestDonateCommand request, CancellationToken ct)
    {
        var settings = options.Value;

        if (request.Amount < settings.GuestMinAmount || request.Amount > settings.GuestMaxAmount)
            return Result<GuestDonationResponseDto>.Failure(AmountOutOfRange,
                $"المبلغ لازم يكون بين {settings.GuestMinAmount} و{settings.GuestMaxAmount} جنيه.");

        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);

        // الحالة المش موجودة أو الموقوفة عن النشر: 404، عشان ما نأكدش وجودها
        if (@case is null || !@case.IsPublished)
            return Result<GuestDonationResponseDto>.Failure(CaseNotFound, "الحالة مش موجودة.");

        // الحالة اللي اتقفلت أو اكتملت مابتقبلش تبرعات جديدة
        if (@case.Status != CaseStatus.Published)
            return Result<GuestDonationResponseDto>.Failure(CaseNotOpen, "الحالة مقفولة أو اكتملت ومابتقبلش تبرعات.");

        // سقف يومي لكل جهاز/عنوان: حد للتبرعات الوهمية
        if (!string.IsNullOrEmpty(request.Fingerprint))
        {
            var since = DateTime.UtcNow.AddHours(-24);
            var recent = await donationRepository.CountGuestDonationsAsync(request.Fingerprint, since, ct);

            if (recent >= settings.GuestDailyCap)
                return Result<GuestDonationResponseDto>.Failure(TooMany,
                    "عدد كبير من التبرعات من نفس الجهاز. جرّب تاني بعد شوية.");
        }

        var referenceCode = await NextFreeReferenceCodeAsync(ct);

        var donation = Donation.CreateGuest(request.Amount, @case.Id, referenceCode, request.Fingerprint);

        await donationRepository.AddAsync(donation, ct);
        await unitOfWork.SaveChangesAsync(ct);

        // الحكيم يعرف إن فيه تبرع ضيف مستني مطابقة التحويل (من غير أي بيانات شخصية)
        await caseUpdateService.NotifyDonationPendingCreatedAsync(
            donation.Id, donation.Amount ?? 0, donation.CaseId, donation.DonorId);

        return Result<GuestDonationResponseDto>.Success(new GuestDonationResponseDto(
            donation.Id,
            donation.ReferenceCode ?? referenceCode,
            donation.Status.ToString()));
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
