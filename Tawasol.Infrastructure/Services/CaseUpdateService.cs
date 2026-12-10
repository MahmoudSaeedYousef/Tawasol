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

        // معاه وقت الاكتمال، عشان شاشة «مكتملة» ترتب بيه من غير ما تقرا الحالة نفسها
        public Task NotifyCaseFulfilledAsync(Guid caseId, DateTime fulfilledAt) =>
            PublishAsync(
                new CaseEventEnvelope("CaseFulfilled", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, Status = "Fulfilled", FulfilledAt = fulfilledAt }),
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

        // قبول الحكيم للتعهد: الكمية بتحجز في البند، فكل شاشات الحالة لازم تتحدّث.
        // بنبعت النسختين: واحدة فيها اسم المتبرع للحكيم وللمتبرع نفسه بس، وواحدة
        // من غير أي بيانات شخصية لمجموعة الحالة، عشان أسماء المتبرعين متوصلش
        // لكل اللي شايفين الحالة. النسخة المسماة بتروح الأول عشان اللي في المجموعتين
        // (الحكيم فاتح الحالة) يشوف الاسم، والعميل بياخد أول حدث ويسيب التاني.
        public async Task NotifyPledgeAcceptedAsync(Guid caseId, Guid itemId, Guid pledgeId, Guid donorId, string? donorName = null, string? itemName = null, int quantity = 0)
        {
            await PublishAsync(
                new CaseEventEnvelope("PledgeAccepted", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new
                    {
                        CaseId = caseId,
                        ItemId = itemId,
                        PledgeId = pledgeId,
                        Status = "Verified",
                        DonorName = donorName,
                        ItemName = itemName,
                        Quantity = quantity
                    }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.User(donorId));

            await PublishAsync(
                new CaseEventEnvelope("PledgeAccepted", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, ItemId = itemId, PledgeId = pledgeId, Status = "Verified" }),
                RealtimeGroups.Case(caseId));
        }

        public Task NotifyPledgeRejectedAsync(Guid caseId, Guid itemId, Guid pledgeId, Guid donorId) =>
            PublishAsync(
                new CaseEventEnvelope("PledgeRejected", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, ItemId = itemId, PledgeId = pledgeId, Status = "Rejected" }),
                RealtimeGroups.Case(caseId), RealtimeGroups.Role("Hakim"), RealtimeGroups.User(donorId));

        // لحظة النشر: مفيش مجموعة مستهدفة، فالحدث بيروح لكل اتصال مسجّل دخول
        // على الـ hub. بياناته: الحالة وعنوانها بس، مفيش أي حاجة شخصية.
        public Task NotifyCasePublishedAsync(Guid caseId, string title) =>
            PublishAsync(
                new CaseEventEnvelope("CasePublished", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, Title = title }));

        public Task NotifyCaseCreatedAsync(Guid caseId, string title, string status, string caseType, Guid createdBy) =>
            PublishAsync(
                new CaseEventEnvelope("CaseCreated", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, Title = title, Status = status, CaseType = caseType, CreatedBy = createdBy }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.Role("Researcher"));

        public Task NotifyCaseUpdatedAsync(Guid caseId, string title, string? description) =>
            PublishAsync(
                new CaseEventEnvelope("CaseUpdated", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, Title = title, Description = description }),
                RealtimeGroups.Case(caseId), RealtimeGroups.Role("Hakim"));

        public Task NotifyCaseAttachmentAddedAsync(Guid caseId, Guid attachmentId, string url, string fileName, string contentType, DateTime uploadDate) =>
            PublishAsync(
                new CaseEventEnvelope("CaseAttachmentAdded", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new
                    {
                        CaseId = caseId,
                        Attachment = new { Id = attachmentId, Url = url, FileName = fileName, ContentType = contentType, UploadDate = uploadDate }
                    }),
                RealtimeGroups.Case(caseId));

        public Task NotifyCaseAttachmentRemovedAsync(Guid caseId, Guid attachmentId) =>
            PublishAsync(
                new CaseEventEnvelope("CaseAttachmentRemoved", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, AttachmentId = attachmentId }),
                RealtimeGroups.Case(caseId));

        public Task NotifyCaseStatusChangedAsync(Guid caseId, string? from, string to, Guid? actorId, string? reason = null) =>
            PublishAsync(
                new CaseEventEnvelope("CaseStatusChanged", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, From = from, To = to, ActorId = actorId, Reason = reason }),
                RealtimeGroups.Case(caseId), RealtimeGroups.Role("Hakim"), RealtimeGroups.Role("Researcher"));

        public Task NotifyCaseReportSubmittedAsync(Guid caseId, Guid reportId, bool isUrgent, int photoCount, DateTime createdAt) =>
            PublishAsync(
                new CaseEventEnvelope("CaseReportSubmitted", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, ReportId = reportId, IsUrgent = isUrgent, PhotoCount = photoCount, CreatedAt = createdAt }),
                RealtimeGroups.Case(caseId), RealtimeGroups.Role("Hakim"));

        public Task NotifyCaseResearchRequestedAsync(Guid caseId, Guid requestedBy) =>
            PublishAsync(
                new CaseEventEnvelope("CaseResearchRequested", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, RequestedBy = requestedBy }),
                RealtimeGroups.Case(caseId), RealtimeGroups.Role("Researcher"));

        // نفس تقسيم التعهد: الاسم للحكيم وللمتبرع بس، ومجموعة الحالة بتاخد نسخة
        // من غير اسم المتبرع ومن غير الـ id بتاعه.
        public async Task NotifyDonationVerifiedAsync(Guid? caseId, Guid donationId, decimal amount, decimal collectedAmount, Guid donorId, string? donorName = null)
        {
            await PublishAsync(
                new CaseEventEnvelope("DonationVerified", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { DonationId = donationId, CaseId = caseId, Amount = amount, CollectedAmount = collectedAmount, DonorId = donorId, DonorName = donorName }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.User(donorId));

            if (caseId.HasValue)
            {
                await PublishAsync(
                    new CaseEventEnvelope("DonationVerified", caseId, DateTime.UtcNow, EnvelopeVersion,
                        new { DonationId = donationId, CaseId = caseId, Amount = amount, CollectedAmount = collectedAmount }),
                    RealtimeGroups.Case(caseId.Value));
            }
        }

        public Task NotifyDonationRejectedAsync(Guid? caseId, Guid donationId, string? reason, Guid donorId)
        {
            var groups = new List<string> { RealtimeGroups.Role("Hakim"), RealtimeGroups.User(donorId) };
            if (caseId.HasValue) groups.Add(RealtimeGroups.Case(caseId.Value));

            return PublishAsync(
                new CaseEventEnvelope("DonationRejected", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { DonationId = donationId, CaseId = caseId, Reason = reason, DonorId = donorId }),
                groups.ToArray());
        }

        // تبرع مالي جديد مستني مراجعة: الحكيم لازم يعرف بيه من غير ما يفتح الشاشة
        public Task NotifyDonationPendingCreatedAsync(Guid donationId, decimal amount, Guid? caseId, Guid donorId)
        {
            var groups = new List<string> { RealtimeGroups.Role("Hakim") };
            if (caseId.HasValue) groups.Add(RealtimeGroups.Case(caseId.Value));

            return PublishAsync(
                new CaseEventEnvelope("DonationPendingCreated", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, DonationId = donationId, Amount = amount, Status = "Pending" }),
                groups.ToArray());
        }

        public Task NotifyFundDonationCreatedAsync(Guid donationId, decimal amount, Guid donorId) =>
            PublishAsync(
                new CaseEventEnvelope("FundDonationCreated", null, DateTime.UtcNow, EnvelopeVersion,
                    new { DonationId = donationId, Amount = amount, DonorId = donorId }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.User(donorId));

        public Task NotifyNotificationCreatedAsync(Guid userId, Guid notificationId, string title, string message) =>
            PublishAsync(
                new CaseEventEnvelope("NotificationCreated", null, DateTime.UtcNow, EnvelopeVersion,
                    new { NotificationId = notificationId, UserId = userId, Title = title, Message = message }),
                RealtimeGroups.User(userId));

        public Task NotifyDeliveryConfirmedAsync(Guid caseId, Guid itemId, int quantity, Guid donorId) =>
            PublishAsync(
                new CaseEventEnvelope("DeliveryConfirmed", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, ItemId = itemId, Quantity = quantity, DonorId = donorId }),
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
