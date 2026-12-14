using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Queries.GetDonationReferenceCode;

public class GetDonationReferenceCodeQueryHandler(IDonationRepository donationRepository)
    : IRequestHandler<GetDonationReferenceCodeQuery, Result<DonationCodeDto>>
{
    // كود خطأ واحد للاتنين: التبرع مش موجود، والتبرع مش بتاعك. الفرق بينهم
    // بيسرّب معلومة عن وجود تبرعات ناس تانية، فالرد واحد.
    public const string NotFound = "DONATION_NOT_FOUND";
    public const string NotReady = "REFERENCE_CODE_NOT_READY";

    public async Task<Result<DonationCodeDto>> Handle(
        GetDonationReferenceCodeQuery request, CancellationToken ct)
    {
        var donation = await donationRepository.GetByIdAsync(request.DonationId, ct);

        // تبرع الضيف مالوش DonorId، فمش بيوصل من هنا (الضيف بيشوف كوده وقت التبرع)
        if (donation is null || donation.DonorId != request.UserId)
            return Result<DonationCodeDto>.Failure(NotFound, "التبرع مش موجود.");

        if (string.IsNullOrWhiteSpace(donation.ReferenceCode))
            return Result<DonationCodeDto>.Failure(NotReady,
                "الكود لسه مش متولّد للتبرع ده. جرب تاني أو كلّم اللجنة.");

        return Result<DonationCodeDto>.Success(new DonationCodeDto(donation.ReferenceCode));
    }
}
