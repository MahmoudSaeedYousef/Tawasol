using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Notifications.HomeBanner;

namespace Tawasol.Application.Features.Notifications.Queries.GetHomeBannerState;

public record GetHomeBannerStateQuery(Guid UserId)
    : IRequest<Result<HomeBannerStateSnapshotDto>>;
