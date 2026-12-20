using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Donations.Commands.CancelAcceptedPledge;

// إلغاء الحكيم لتعهد مقبول (Verified): الكمية المحجوزة بتتحرر وترجع
// مفتوحة لغيره. Reason إلزامي (عكس رفض المعلّق) وبيوصل للمتعهد في
// الإشعار وفي تعهداته. المعلّق مكانه مسار الرفض القائم، مش ده.
public record CancelAcceptedPledgeCommand(Guid PledgeId, string? Reason = null) : IRequest<Result<bool>>;
