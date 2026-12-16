using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Admin;

namespace Tawasol.Application.Features.Admin.Commands.AddTestExemption;

// إضافة استثناء تجربة (جهاز أو حساب) من الحكيم بس.
// Type: "device" ومعاه Fingerprint (نفس قيمة X-Device-Id اللي
// الموبايل بيبعتها، وبتتخزن مهشّمة)، أو "account" ومعاه
// AccountIdentifier (رقم موبايل أو معرّف مستخدم، ولازم يحلّ
// لحساب موجود فعلاً).
public record AddTestExemptionCommand(
    string Type,
    string? Fingerprint,
    string? AccountIdentifier,
    string? Label,
    Guid ActorId,
    bool IsHakim) : IRequest<Result<TestExemptionDto>>;
