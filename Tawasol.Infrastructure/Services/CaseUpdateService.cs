using System;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.SignalR;
using Tawasol.Application.Common.Realtime;
using Tawasol.Application.Features.Cases.Queries.GetVillageStats;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Infrastructure.Hubs;

namespace Tawasol.Infrastructure.Services
{
    public class CaseUpdateService : ICaseUpdateService
    {
        private const int EnvelopeVersion = 1;

        private readonly IHubContext<CaseHub, ICaseClient> _hubContext;
        private readonly IMediator _mediator;

        public CaseUpdateService(IHubContext<CaseHub, ICaseClient> hubContext, IMediator mediator)
        {
            _hubContext = hubContext;
            _mediator = mediator;
        }

        // كل بث بيمر من هنا: بدون Clients.All لما تكون في مجموعات مستهدفة
        public async Task PublishAsync(CaseEventEnvelope envelope, params string[] groups)
        {
            if (groups is { Length: > 0 })
                await _hubContext.Clients.Groups(groups).ReceiveCaseEvent(envelope);
            else
                await _hubContext.Clients.All.ReceiveCaseEvent(envelope);
        }

        public Task NotifyCaseClosedAsync(Guid caseId) =>
            PublishAsync(
                new CaseEventEnvelope("CaseClosed", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, Status = "Closed" }),
                RealtimeGroups.Case(caseId), RealtimeGroups.Role("Hakim"), RealtimeGroups.Role("Researcher"));

        public Task NotifyPledgeCreatedAsync(Guid caseId, Guid itemId, Guid donorId) =>
            PublishAsync(
                new CaseEventEnvelope("PledgeCreated", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, ItemId = itemId, Status = "Pledged" }),
                RealtimeGroups.Case(caseId), RealtimeGroups.Role("Hakim"), RealtimeGroups.User(donorId));

        public Task NotifyPledgeCancelledAsync(Guid caseId, Guid itemId, Guid donorId) =>
            PublishAsync(
                new CaseEventEnvelope("PledgeCancelled", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, ItemId = itemId, Status = "Cancelled" }),
                RealtimeGroups.Case(caseId), RealtimeGroups.Role("Hakim"), RealtimeGroups.User(donorId));

        public async Task NotifyVillageStatsUpdatedAsync()
        {
            var stats = await _mediator.Send(new GetVillageStatsQuery());
            var payload = stats.Data ?? new VillageStatsResponseDto();

            await PublishAsync(
                new CaseEventEnvelope("VillageStatsUpdated", null, DateTime.UtcNow, EnvelopeVersion, payload),
                RealtimeGroups.Stats);
        }
    }
}
