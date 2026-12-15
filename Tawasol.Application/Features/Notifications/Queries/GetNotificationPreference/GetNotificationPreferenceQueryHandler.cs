using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Notifications.Queries.GetNotificationPreference;

public class GetNotificationPreferenceQueryHandler(IUserRepository userRepository)
    : IRequestHandler<GetNotificationPreferenceQuery, Result<bool>>
{
    public async Task<Result<bool>> Handle(GetNotificationPreferenceQuery request, CancellationToken ct)
    {
        var user = await userRepository.GetByIdAsync(request.UserId, ct);
        if (user == null) return Result<bool>.Failure("User not found.");

        return Result<bool>.Success(user.NotificationsEnabled);
    }
}
