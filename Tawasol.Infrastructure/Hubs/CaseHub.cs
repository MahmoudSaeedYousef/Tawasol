using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using Tawasol.Application.Common.Realtime;
using Tawasol.Application.Common.Security;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Infrastructure.Hubs
{
    // الاتصال نفسه مفتوح عشان الزائر يشوف رسايل التحديث العامة الآمنة
    // ومتابع التبرع بالكود يقدر ينضم لمجموعة تبرعه. الحماية جوه الـhub:
    // role/user/authenticated من التوكن، والزائر في public بس، ولو تابع
    // حالة منشورة يدخل public-case المنقّاة مش مجموعة الحالة الداخلية.
    // التوكن بييجي من access_token (Program.cs).
    public class CaseHub(
        ICaseRepository caseRepository,
        IDonationRepository donationRepository,
        IInKindDonationRepository inKindDonationRepository) : Hub<ICaseClient>
    {
        // محاولات تخمين الكود على نفس الاتصال محدودة، زي rate limit التتبع
        private const int MaxFailedCodeJoins = 10;
        private const string FailedCodeJoinsKey = "__failed_code_joins";

        public override async Task OnConnectedAsync()
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, RealtimeGroups.Public);

            if (IsAuthenticated)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, RealtimeGroups.Authenticated);

                if (Guid.TryParse(Context.UserIdentifier, out var userId))
                    await Groups.AddToGroupAsync(Context.ConnectionId, RealtimeGroups.User(userId));

                foreach (var role in Roles())
                    await Groups.AddToGroupAsync(Context.ConnectionId, RealtimeGroups.Role(role));
            }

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

            // الزائر في النسخة العامة المنقّاة بس؛ مجموعة الحالة الداخلية
            // فيها أحداث تقارير وبحث ما تطلعش لغير المسجّلين المختصين.
            var group = IsAuthenticated
                ? RealtimeGroups.Case(caseId)
                : RealtimeGroups.PublicCase(caseId);
            await Groups.AddToGroupAsync(Context.ConnectionId, group);
        }

        public async Task LeaveCase(Guid caseId)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, RealtimeGroups.Case(caseId));
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, RealtimeGroups.PublicCase(caseId));
        }

        // إحصائيات عامة مجمّعة، الزائر كمان يقدر يتابعها
        public Task JoinStats() =>
            Groups.AddToGroupAsync(Context.ConnectionId, RealtimeGroups.Stats);

        public Task LeaveStats() =>
            Groups.RemoveFromGroupAsync(Context.ConnectionId, RealtimeGroups.Stats);

        // تتبع تبرع بالكود المرجعي: الكود نفسه هو المفتاح (نفس قاعدة شاشة
        // التتبع)، فالانضمام مسموح من غير حساب بعد ما السيرفر يتحقق إن
        // الكود موجود فعلاً. بيرجع معرّف التبرع عشان العميل يطابق الأحداث.
        public async Task<Guid> JoinDonationByCode(string code)
        {
            if (!GuestReferenceCode.IsValid(code))
                throw FailCodeJoin();

            var normalized = GuestReferenceCode.Normalize(code);

            var financial = await donationRepository.GetByReferenceCodeAsync(
                normalized, Context.ConnectionAborted);
            var donationId = financial?.Donation.Id;

            if (donationId is null)
            {
                var inKind = await inKindDonationRepository.GetByReferenceCodeAsync(
                    normalized, Context.ConnectionAborted);
                donationId = inKind?.Donation.Id;
            }

            if (donationId is null)
                throw FailCodeJoin();

            await Groups.AddToGroupAsync(
                Context.ConnectionId, RealtimeGroups.Donation(donationId.Value));
            return donationId.Value;
        }

        public Task LeaveDonation(Guid donationId) =>
            Groups.RemoveFromGroupAsync(Context.ConnectionId, RealtimeGroups.Donation(donationId));

        private bool IsAuthenticated => Context.User?.Identity?.IsAuthenticated == true;

        private HubException FailCodeJoin()
        {
            var failed = Context.Items.TryGetValue(FailedCodeJoinsKey, out var value) && value is int count
                ? count + 1
                : 1;
            Context.Items[FailedCodeJoinsKey] = failed;

            if (failed >= MaxFailedCodeJoins)
                Context.Abort();

            return new HubException("Donation not found.");
        }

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
