using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Admin;

namespace Tawasol.Application.Features.Admin.Queries.GetUsers;

// قائمة المستخدمين والباحثين للحكيم: بحث بالاسم أو الموبايل، وفلترة بالدور أو الحالة.
public record GetUsersQuery(
    int PageNumber,
    int PageSize,
    string? Search,
    string? Role,
    string? Status) : IRequest<PagedResult<UserListItemDto>>;
