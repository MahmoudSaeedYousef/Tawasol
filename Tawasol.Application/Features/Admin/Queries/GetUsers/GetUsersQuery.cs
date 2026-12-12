using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Admin;

namespace Tawasol.Application.Features.Admin.Queries.GetUsers;

// قائمة المستخدمين والباحثين للحكيم: بحث بالاسم أو الموبايل، وفلترة بالدور أو الحالة.
public record GetUsersQuery(
    int PageNumber,
    int PageSize,
    string? Search,
    // فلترة بحالة الهوية (notSubmitted/pending/verified/rejected) وترتيب النتايج
    string? IdentityStatus,
    string? Sort,
    string? Role,
    string? Status) : IRequest<PagedResult<UserListItemDto>>;
