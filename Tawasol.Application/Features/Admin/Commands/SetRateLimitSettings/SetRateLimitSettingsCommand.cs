using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Admin;

namespace Tawasol.Application.Features.Admin.Commands.SetRateLimitSettings;

// قلب مفتاح قواعد حد المحاولات المؤقت (الحكيم بس): إيقافه
// بيوقف حدود المحاولات عن الكل مؤقتاً وقت التجربة، وتشغيله
// بيرجّعها، واستثناءات التجربة شغالة في الحالتين. قواعد أمان
// الفلوس (المتبقي، الطابور، الفائض، القناة والإيصال، منع
// التكرار، الصلاحيات) مش داخلة تحت المفتاح أصلاً.
public record SetRateLimitSettingsCommand(bool Enabled, Guid ActorId, bool IsHakim)
    : IRequest<Result<RateLimitSettingsDto>>;
