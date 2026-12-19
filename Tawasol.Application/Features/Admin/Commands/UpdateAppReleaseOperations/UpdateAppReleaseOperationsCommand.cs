using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.AppReleases;

namespace Tawasol.Application.Features.Admin.Commands.UpdateAppReleaseOperations;

// إيقاف/استئناف عرض إصدار وتدرجه الفعّال من الحكيم، بسبب مكتوب.
// دي قيود تشغيلية تقلّل العرض بس ولا تمس الحقول الموقّعة، فالإيقاف
// الطارئ يشتغل فورًا من غير مفتاح التوقيع.
public record UpdateAppReleaseOperationsCommand(
    string Channel,
    string Platform,
    bool Paused,
    int? EffectiveRolloutPercent,
    string Reason,
    Guid ActorId) : IRequest<Result<AppReleaseManifestDto>>;
