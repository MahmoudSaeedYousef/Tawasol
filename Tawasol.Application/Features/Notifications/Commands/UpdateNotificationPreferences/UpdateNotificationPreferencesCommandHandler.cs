using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Notifications;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Notifications.Commands.UpdateNotificationPreferences;

public class UpdateNotificationPreferencesCommandHandler(
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService? caseUpdateService = null)
    : IRequestHandler<UpdateNotificationPreferencesCommand, Result<NotificationPreferencesDto>>
{
    public async Task<Result<NotificationPreferencesDto>> Handle(
        UpdateNotificationPreferencesCommand request, CancellationToken ct)
    {
        var user = await userRepository.GetByIdAsync(request.UserId, ct);
        if (user == null)
            return Result<NotificationPreferencesDto>.Failure("User not found.");

        var preferences = request.Preferences;

        // الحرج ما بيُكتمش من التصنيفات: رفض صريح بدل تجاهل صامت،
        // عشان أي عميل يبعت كتمه يعرف إن الوعد ده مش موجود.
        // الصمت الكامل مكانه السويتش العام.
        if (!preferences.CriticalEnabled)
            return Result<NotificationPreferencesDto>.Failure(
                "الإشعارات الحرجة بميعاد ما بتتكتمش لوحدها؛ اقفل الإشعارات كلها من السويتش العام لو عايز صمت كامل.");

        if (!preferences.TryParseDeliveryMode(out var deliveryMode))
            return Result<NotificationPreferencesDto>.Failure(
                "طريقة الوصول لازم تكون instant أو summary.");

        try
        {
            user.SetNotificationPreferences(
                preferences.Enabled,
                preferences.PersonalEnabled,
                preferences.RemindersEnabled,
                preferences.ReviewQueueEnabled,
                preferences.GeneralEnabled,
                preferences.QuietStartHour,
                preferences.QuietEndHour,
                deliveryMode);
        }
        catch (DomainException ex)
        {
            return Result<NotificationPreferencesDto>.Failure(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(ct);

        if (caseUpdateService is not null)
            await caseUpdateService.NotifyNotificationPreferencesChangedAsync(request.UserId);

        return Result<NotificationPreferencesDto>.Success(
            NotificationPreferencesDto.From(user),
            "Notification preferences updated.");
    }
}
