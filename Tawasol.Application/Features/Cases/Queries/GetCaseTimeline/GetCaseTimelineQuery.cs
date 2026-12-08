using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Cases;

namespace Tawasol.Application.Features.Cases.Queries.GetCaseTimeline;

public record GetCaseTimelineQuery(
    Guid CaseId,
    PaginationParams Pagination) : IRequest<PagedResult<CaseTimelineEventDto>>;
