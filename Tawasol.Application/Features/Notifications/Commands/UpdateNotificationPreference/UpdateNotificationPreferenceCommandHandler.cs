using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Notifications.Commands.UpdateNotificationPreference;

public class UpdateNotificationPreferenceCommandHandler(
    IUserRepository userRepository,
    IUnitOfWork unitOfWork)
    : IRequestHandler<UpdateNotificationPreferenceCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(UpdateNotificationPreferenceCommand request, CancellationToken ct)
    {
        var user = await userRepository.GetByIdAsync(request.UserId, ct);
        if (user == null) return Result<bool>.Failure("User not found.");

        user.SetNotificationsEnabled(request.Enabled);
        await unitOfWork.SaveChangesAsync(ct);

        return Result<bool>.Success(user.NotificationsEnabled, "Notification preference updated.");
    }
}
