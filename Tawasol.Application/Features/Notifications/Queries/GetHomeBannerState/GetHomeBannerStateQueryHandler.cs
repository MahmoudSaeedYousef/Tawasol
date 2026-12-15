using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Notifications.HomeBanner;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Notifications.Queries.GetHomeBannerState;

public class GetHomeBannerStateQueryHandler(IHomeBannerStateRepository repository)
    : IRequestHandler<GetHomeBannerStateQuery, Result<HomeBannerStateSnapshotDto>>
{
    public async Task<Result<HomeBannerStateSnapshotDto>> Handle(
        GetHomeBannerStateQuery request, CancellationToken ct)
    {
        var states = await repository.GetByUserIdAsync(request.UserId, ct);
        return Result<HomeBannerStateSnapshotDto>.Success(
            HomeBannerStateMapping.Snapshot(states));
    }
}
