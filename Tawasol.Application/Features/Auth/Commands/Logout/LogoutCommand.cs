using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Auth.Commands.Logout;

// userId اختياري: الخروج بقى بالإبطال بالرمز نفسه، فمش محتاج access
// صالح. لو الطلب مصادَق (عميل قديم) بيتبعت معرّف المستخدم كتحقق زيادة.
public record LogoutCommand(
    Guid? UserId,
    string RefreshToken,
    string? DeviceToken = null,
    string? DeviceId = null) : IRequest<Result<bool>>;
