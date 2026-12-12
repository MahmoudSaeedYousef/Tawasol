using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Admin;

namespace Tawasol.Application.Interfaces.Services;

// إدارة المستخدمين من لوحة الحكيم (التنفيذ في Infrastructure).
public interface IUserAdminService
{
    Task<PagedResult<UserListItemDto>> GetUsersAsync(
        int pageNumber,
        int pageSize,
        string? search,
        string? role,
        string? status,
        string? identityStatus,
        string? sort,
        CancellationToken ct = default);

    Task<Result<bool>> UpdateUserAsync(
        Guid userId,
        string fullName,
        string phoneNumber,
        string? role,
        Guid actorId,
        CancellationToken ct = default);

    // تعطيل بسب اختياري: السبب بيتحفظ مع وقت التعطيل
    Task<Result<bool>> SuspendUserAsync(
        Guid userId,
        string? reason,
        Guid actorId,
        CancellationToken ct = default);

    Task<Result<bool>> SetUserActiveAsync(
        Guid userId,
        bool isActive,
        Guid actorId,
        CancellationToken ct = default);
}
