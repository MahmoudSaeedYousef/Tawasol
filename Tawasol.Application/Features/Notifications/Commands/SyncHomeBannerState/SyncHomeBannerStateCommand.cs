using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Notifications.HomeBanner;

namespace Tawasol.Application.Features.Notifications.Commands.SyncHomeBannerState;

public record SyncHomeBannerStateCommand(
    Guid UserId,
    List<HomeBannerStateEntryDto> Entries,
    bool Migration = false)
    : IRequest<Result<HomeBannerStateSnapshotDto>>;
