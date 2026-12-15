using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Notifications.Commands.UpdateNotificationPreference;

// سويتش «الإشعارات»: بيتحفظ على الحساب، وFcmService بيقراه قبل أي push.
public record UpdateNotificationPreferenceCommand(Guid UserId, bool Enabled) : IRequest<Result<bool>>;
