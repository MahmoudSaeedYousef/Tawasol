using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Infrastructure.Services;

// الفاعل بيجي من التوكن نفسه، مش من البودي، فمينفدرش حد يزوّره.
public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid? UserId
    {
        get
        {
            var value = accessor.HttpContext?.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(value, out var id) ? id : null;
        }
    }

    public string? Role => accessor.HttpContext?.User?.FindFirst(ClaimTypes.Role)?.Value;
}
