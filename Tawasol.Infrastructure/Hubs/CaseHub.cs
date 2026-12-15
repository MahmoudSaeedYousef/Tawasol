using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Tawasol.Application.Common.Realtime;
using Tawasol.Application.Common.Security;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Hubs
{
    // الاتصال محمي: التوكن بييجي من access_token (Program.cs)، والانضمام للـ role/user تلقائي من التوكن
    [Authorize]
    public class CaseHub(ICaseRepository caseRepository) : Hub<ICaseClient>
    {
        public override async Task OnConnectedAsync()
        {
            if (Guid.TryParse(Context.UserIdentifier, out var userId))
                await Groups.AddToGroupAsync(Context.ConnectionId, RealtimeGroups.User(userId));

            foreach (var role in Roles())
                await Groups.AddToGroupAsync(Context.ConnectionId, RealtimeGroups.Role(role));

            await base.OnConnectedAsync();
        }

        // الانضمام لمجموعة حالة واحدة: يتحقق من وجود الحالة ومن صلاحية المنادي
        public async Task JoinCase(Guid caseId)
        {
            var @case = await caseRepository.GetByIdAsync(caseId, Context.ConnectionAborted);
            if (@case == null)
                throw new HubException("Case not found.");

            if (!CanView(@case))
                throw new HubException("Forbidden.");

            await Groups.AddToGroupAsync(Context.ConnectionId, RealtimeGroups.Case(caseId));
        }

        public Task LeaveCase(Guid caseId) =>
            Groups.RemoveFromGroupAsync(Context.ConnectionId, RealtimeGroups.Case(caseId));

        public Task JoinStats() =>
            Groups.AddToGroupAsync(Context.ConnectionId, RealtimeGroups.Stats);

        public Task LeaveStats() =>
            Groups.RemoveFromGroupAsync(Context.ConnectionId, RealtimeGroups.Stats);

        private IEnumerable<string> Roles() =>
            Context.User?.FindAll(ClaimTypes.Role).Select(c => c.Value) ?? Enumerable.Empty<string>();

        // نفس قواعد قراءة الحالة بالظبط: الموقوفة عن النشر للحكيم بس،
        // والمستنية تأكيد هوية لصاحبها والحكيم، والباحث في نطاقه بس.
        // قبل كده أي مسجل كان ينضم لمجموعة أي حالة منشورة حتى لو موقوفة
        // عن النشر أو مستنية هوية، فيوصله أحداثها لحظياً.
        private bool CanView(Case @case)
        {
            var role = Context.User?.IsInRole(CaseAccess.HakimRole) == true ? CaseAccess.HakimRole
                : Context.User?.IsInRole(CaseAccess.ResearcherRole) == true ? CaseAccess.ResearcherRole
                : null;
            Guid? userId = Guid.TryParse(Context.UserIdentifier, out var parsed) ? parsed : null;

            if (!@case.IsPublished && !CaseAccess.IsHakim(role)) return false;
            return CaseAccess.CanView(@case, userId, role);
        }
    }
}
