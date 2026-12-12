using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Admin;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Admin.Queries.GetUsers;

public class GetUsersQueryHandler(IUserAdminService userAdminService)
    : IRequestHandler<GetUsersQuery, PagedResult<UserListItemDto>>
{
    public Task<PagedResult<UserListItemDto>> Handle(GetUsersQuery request, CancellationToken ct)
        => userAdminService.GetUsersAsync(
            request.PageNumber,
            request.PageSize,
            request.Search,
            request.Role,
            request.Status,
            request.IdentityStatus,
            request.Sort,
            ct);
}
