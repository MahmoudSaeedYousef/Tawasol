using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Commands.ExtendDonationDeadline;

public class ExtendDonationDeadlineCommandHandler(
    IDonationRepository donationRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<ExtendDonationDeadlineCommand, Result<DateTime>>
{
    public async Task<Result<DateTime>> Handle(ExtendDonationDeadlineCommand request, CancellationToken ct)
    {
        var donation = await donationRepository.GetByIdForUpdateAsync(request.DonationId, ct);
        if (donation == null) return Result<DateTime>.Failure("التبرع مش موجود.");

        try
        {
            donation.Extend(DateTime.UtcNow);
        }
        catch (DomainException ex)
        {
            return Result<DateTime>.Failure(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(ct);

        // المتعهد يعرف إن المهلة اتمددت: حدث باسمه بيوصل لصاحب
        // الطلب نفسه، بدل DonationPendingCreated اللي كان بيروح
        // للحكيم ومجموعة الحالة والعامة ومش لصاحب الطلب.
        await caseUpdateService.NotifyDonationDeadlineExtendedAsync(
            donation.CaseId, donation.Id, donation.DonorId, donation.IsSuspended);

        var deadline = donation.IsSuspended
            ? donation.CompletionDeadlineUtc!.Value
            : donation.ConfirmDeadline!.Value;
        return Result<DateTime>.Success(deadline,
            "اتمددت المهلة 72 ساعة من دلوقتي.");
    }
}
