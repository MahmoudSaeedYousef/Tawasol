using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Users;

namespace Tawasol.Application.Features.Users.Commands.ReviewIdentity;

// قرار الحكيم في صورة البطاقة: موافقة أو رفض بسبب مكتوب إلزامي
public record ReviewIdentityCommand(Guid UserId, bool Approve, string? Reason, Guid ReviewerId)
    : IRequest<Result<ReviewIdentityResponseDto>>;
