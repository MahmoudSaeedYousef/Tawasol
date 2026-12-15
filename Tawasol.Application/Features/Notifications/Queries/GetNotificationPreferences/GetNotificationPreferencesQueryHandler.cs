using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Notifications;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Notifications.Queries.GetNotificationPreferences;

public class GetNotificationPreferencesQueryHandler(IUserRepository userRepository)
    : IRequestHandler<GetNotificationPreferencesQuery, Result<NotificationPreferencesDto>>
{
    public async Task<Result<NotificationPreferencesDto>> Handle(
        GetNotificationPreferencesQuery request, CancellationToken ct)
    {
        var user = await userRepository.GetByIdAsync(request.UserId, ct);
        if (user == null)
            return Result<NotificationPreferencesDto>.Failure("User not found.");

        return Result<NotificationPreferencesDto>.Success(
            NotificationPreferencesDto.From(user));
    }
}
