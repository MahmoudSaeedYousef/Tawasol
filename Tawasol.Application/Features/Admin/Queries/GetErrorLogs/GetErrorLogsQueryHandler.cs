using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Admin;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Admin.Queries.GetErrorLogs;

public class GetErrorLogsQueryHandler(IErrorLogQueryService errorLogQueryService)
    : IRequestHandler<GetErrorLogsQuery, PagedResult<ErrorLogDto>>
{
    public Task<PagedResult<ErrorLogDto>> Handle(GetErrorLogsQuery request, CancellationToken ct)
        => errorLogQueryService.GetAsync(
            request.PageNumber,
            request.PageSize,
            request.Category,
            request.Search,
            ct);
}
