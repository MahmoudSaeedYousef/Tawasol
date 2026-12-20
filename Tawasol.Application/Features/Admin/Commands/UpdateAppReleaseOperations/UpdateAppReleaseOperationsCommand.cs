using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.AppReleases;

namespace Tawasol.Application.Features.Admin.Commands.UpdateAppReleaseOperations;

// إيقاف/استئناف عرض إصدار وتدرجه الفعّال ودرجة إلزامه التشغيلية
// من الحكيم، بسبب مكتوب. دي قيود تشغيلية بره التوقيع ولا تمس
// الحقول الموقّعة، فالإيقاف الطارئ ورفع الدرجة يشتغلوا فورًا من
// غير مفتاح التوقيع. Urgency بـnull معناها بلا تغيير للدرجة،
// وForceFromUtc مع درجة معناها مهلتها (null بلا مهلة)، ولوحدها
// بتحدّث مهلة الدرجة الحالية.
public record UpdateAppReleaseOperationsCommand(
    string Channel,
    string Platform,
    bool Paused,
    int? EffectiveRolloutPercent,
    string Reason,
    Guid ActorId,
    string? Urgency = null,
    DateTime? ForceFromUtc = null) : IRequest<Result<AppReleaseManifestDto>>;
