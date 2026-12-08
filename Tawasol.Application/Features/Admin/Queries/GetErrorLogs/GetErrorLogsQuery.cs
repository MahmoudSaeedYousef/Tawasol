using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Admin;

namespace Tawasol.Application.Features.Admin.Queries.GetErrorLogs;

// قراءة سجل الأخطاء بترقيم صفحات: للحكيم بس، وفلترة اختيارية بالتصنيف
// أو بنص في المسار.
public record GetErrorLogsQuery(
    int PageNumber,
    int PageSize,
    string? Category,
    string? Search) : IRequest<PagedResult<ErrorLogDto>>;
