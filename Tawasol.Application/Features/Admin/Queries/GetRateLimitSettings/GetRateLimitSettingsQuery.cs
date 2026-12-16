using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Admin;

namespace Tawasol.Application.Features.Admin.Queries.GetRateLimitSettings;

// حالة مفتاح قواعد حد المحاولات المؤقت (الحكيم بس).
// الافتراضي Enabled = true لو الصف لسه ما اتكتبش.
public record GetRateLimitSettingsQuery(bool IsHakim)
    : IRequest<Result<RateLimitSettingsDto>>;
