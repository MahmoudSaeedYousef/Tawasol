using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Queries.GetCaseTimeline;

public class GetCaseTimelineQueryHandler(
    ICaseRepository caseRepository,
    ICaseEventRepository caseEventRepository,
    IUserRepository userRepository)
    : IRequestHandler<GetCaseTimelineQuery, PagedResult<CaseTimelineEventDto>>
{
    private const int DefaultPageSize = 50;
    private const int MaxPageSize = 200;

    public async Task<PagedResult<CaseTimelineEventDto>> Handle(GetCaseTimelineQuery request, CancellationToken ct)
    {
        var pageNumber = request.Pagination.PageNumber <= 0 ? 1 : request.Pagination.PageNumber;
        var pageSize = request.Pagination.PageSize <= 0
            ? DefaultPageSize
            : Math.Min(request.Pagination.PageSize, MaxPageSize);

        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return PagedResult<CaseTimelineEventDto>.Failure("الحالة غير موجودة.", "الحالة غير موجودة.");

        var (events, total) = await caseEventRepository.GetTimelineAsync(request.CaseId, pageNumber, pageSize, ct);

        // أسماء الفاعلين بتتجاب مرة واحدة للصفحة كلها
        var actorIds = events
            .Where(e => e.ActorId.HasValue)
            .Select(e => e.ActorId!.Value)
            .Distinct()
            .ToList();

        var actors = actorIds.Count == 0
            ? new List<User>()
            : await userRepository.GetByIdsAsync(actorIds, ct);

        var names = actors.ToDictionary(u => u.Id, u => u.FullName);

        var items = new List<CaseTimelineEventDto>(events.Count);
        foreach (var item in events)
        {
            string? actorName = null;
            if (item.ActorId.HasValue)
                names.TryGetValue(item.ActorId.Value, out actorName);

            items.Add(new CaseTimelineEventDto(
                item.Id,
                item.OccurredAt,
                item.EventType,
                item.ActorId,
                actorName,
                item.ActorRole,
                item.FromStatus,
                item.ToStatus,
                item.EntityType,
                item.EntityId,
                item.Summary,
                item.Data));
        }

        return PagedResult<CaseTimelineEventDto>.Success(items, total, pageNumber, pageSize);
    }
}
