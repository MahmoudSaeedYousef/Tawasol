using System;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Realtime;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.Donations;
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
        private readonly ILogger<CaseUpdateService>? _logger;

        public CaseUpdateService(
            IHubContext<CaseHub, ICaseClient> hubContext, IMediator mediator,
            ILogger<CaseUpdateService>? logger = null)
        {
            _hubContext = hubContext;
            _mediator = mediator;
            _logger = logger;
        }

        // كل بث بيمر من هنا: بدون Clients.All لما تكون في مجموعات مستهدفة.
        // أحداث البيانات الحية المنقّاة (مبالغ وحالات من غير بيانات شخصية)
        // بتروح لمجموعة public كمان: اللي واقف على الرئيسية أو قائمة
        // الحالات مش منضم لمجموعة حالة بعينها، ومن غير public أرقامه
        // ما بتتحدّثش لحظيًا. تحديث البيانات مش إشعار، فما بيخضعش
        // لتفضيلات الإشعارات ولا لمحرك القرار.
        // البث طرفي دايمًا: العملية اتحفظت قبل ما نوصل هنا، ففشل
        // البث يتسجل ويمشي، عمره ما يرجع «فشل» لعملية نجحت فيخلي
        // صاحبها يعيدها. اللي فاته البث بيلاقي الحقيقة لما يفتح.
        public async Task PublishAsync(CaseEventEnvelope envelope, params string[] groups)
        {
            try
            {
                if (groups is { Length: > 0 })
                    await _hubContext.Clients.Groups(groups).ReceiveCaseEvent(envelope);
                else
                    await _hubContext.Clients.All.ReceiveCaseEvent(envelope);

                // سطر واحد لكل بث فعلي: ده المدخل اللي يتحقق منه إن
                // التحديث اللحظي اتبعت فعلاً ولمين، بدل نبضات الاتصال
                // اللي كانت مالية اللوج من غير معلومة.
                _logger?.LogInformation(
                    "SignalR {EventType} -> {Target} (حالة {CaseId})",
                    envelope.EventType,
                    groups is { Length: > 0 } ? string.Join(", ", groups) : "الكل",
                    envelope.CaseId);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "تعذر بث حدث {EventType} لحالة {CaseId}",
                    envelope.EventType, envelope.CaseId);
            }
        }

        // معاه وقت الاكتمال وعنوان الحالة: وقت للترتيب في شاشة «مكتملة»،
        // وعنوان عشان الشريط الطاير يكتب «الحالة X اكتملت» من غير ما يقرا الحالة.
        // الحالة وصلت الهدف بالتعهدات: إعلان «مكتملة في انتظار تأكيد الحكيم».
        // مفيش بيانات شخصية في الحدث، فبيروح لمجموعة الحالة كمان.
        public Task NotifyCaseAwaitingConfirmationAsync(Guid caseId, decimal pledgedAmount, decimal targetAmount, string? title = null) =>
            PublishAsync(
                new CaseEventEnvelope("CaseAwaitingConfirmation", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, PledgedAmount = pledgedAmount, TargetAmount = targetAmount, Title = title }),
                RealtimeGroups.Case(caseId), RealtimeGroups.PublicCase(caseId), RealtimeGroups.Public,
                RealtimeGroups.Role("Hakim"), RealtimeGroups.Role("Researcher"));

        public Task NotifyCaseFulfilledAsync(Guid caseId, DateTime fulfilledAt, string? title = null) =>
            PublishAsync(
                new CaseEventEnvelope("CaseFulfilled", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, Status = "Fulfilled", FulfilledAt = fulfilledAt, Title = title }),
                RealtimeGroups.Case(caseId), RealtimeGroups.PublicCase(caseId), RealtimeGroups.Public,
                RealtimeGroups.Role("Hakim"), RealtimeGroups.Role("Researcher"));

        // تعهد عيني جديد: نفس تقسيم القبول. النسخة اللي فيها الاسم الحقيقي بتروح
        // للحكيم وللمتعهد نفسه الأول، ومجموعة الحالة بتاخد نسخة فيها الاسم البديل
        // (لو المتعهد مخفي) أو الاسم العادي، ومعاها اسم البند والكمية للشريط الطاير.
        public async Task NotifyPledgeCreatedAsync(Guid caseId, Guid itemId, Guid donorId, string? donorName = null, string? itemName = null, int quantity = 0, bool isAnonymous = false, Guid? pledgeId = null)
        {
            await PublishAsync(
                new CaseEventEnvelope("PledgeCreated", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new
                    {
                        CaseId = caseId,
                        ItemId = itemId,
                        PledgeId = pledgeId,
                        Status = "Pledged",
                        DonorName = donorName,
                        ItemName = itemName,
                        Quantity = quantity
                    }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.User(donorId));

            // لمجموعة الحالة: مفيش DonorId، والاسم بيتحول للبديل لو مخفي
            var publicDonorName = DonorVisibility.ResolveName(
                isAnonymous, donorName, isInKind: true, donorId, viewerId: null, viewerRole: null);

            await PublishAsync(
                new CaseEventEnvelope("PledgeCreated", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new
                    {
                        CaseId = caseId,
                        ItemId = itemId,
                        PledgeId = pledgeId,
                        Status = "Pledged",
                        DonorName = publicDonorName,
                        ItemName = itemName,
                        Quantity = quantity
                    }),
                RealtimeGroups.Case(caseId), RealtimeGroups.PublicCase(caseId), RealtimeGroups.Public);
        }

        // إلغاء التعهد: PledgeId بيتبعت للكل عشان الشريط يعرف يمسح/يحدّث الشريط
        // بتاع التعهد ده، لكن DonorId بيفضل للحكيم وللمتعهد نفسه بس (نفس تقسيم
        // PledgeRejected)، ومجموعة الحالة بتاخد اسم البند والكمية من غير DonorId.
        public async Task NotifyPledgeCancelledAsync(Guid caseId, Guid itemId, Guid pledgeId, Guid donorId, string? itemName = null, int quantity = 0, string? reason = null)
        {
            await PublishAsync(
                new CaseEventEnvelope("PledgeCancelled", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new
                    {
                        CaseId = caseId,
                        ItemId = itemId,
                        PledgeId = pledgeId,
                        Status = "Cancelled",
                        DonorId = donorId,
                        // سبب إلغاء الحكيم: للحكيم وللمتعهد بس، ومش في
                        // نسخة مجموعة الحالة تحت
                        Reason = reason,
                        ItemName = itemName,
                        Quantity = quantity
                    }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.User(donorId));

            await PublishAsync(
                new CaseEventEnvelope("PledgeCancelled", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new
                    {
                        CaseId = caseId,
                        ItemId = itemId,
                        PledgeId = pledgeId,
                        Status = "Cancelled",
                        ItemName = itemName,
                        Quantity = quantity
                    }),
                RealtimeGroups.Case(caseId), RealtimeGroups.PublicCase(caseId), RealtimeGroups.Donation(pledgeId), RealtimeGroups.Public);
        }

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
                RealtimeGroups.Case(caseId), RealtimeGroups.PublicCase(caseId), RealtimeGroups.Donation(pledgeId), RealtimeGroups.Public);
        }

        // رفض التعهد: السبب للحكيم ولصاحب التعهد بس (المسجل بحسابه،
        // والضيف بمجموعة تتبع الكود). مجموعة الحالة والعامة بياخدوا
        // إشارة الرفض من غير السبب ومن غير DonorId.
        public async Task NotifyPledgeRejectedAsync(Guid caseId, Guid itemId, Guid pledgeId, Guid donorId, string? reason = null, string? itemName = null, int quantity = 0)
        {
            await PublishAsync(
                new CaseEventEnvelope("PledgeRejected", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new
                    {
                        CaseId = caseId,
                        ItemId = itemId,
                        PledgeId = pledgeId,
                        Status = "Rejected",
                        DonorId = donorId,
                        Reason = reason,
                        ItemName = itemName,
                        Quantity = quantity
                    }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.User(donorId));

            // متتبع الكود هو صاحب التعهد نفسه، فبياخد السبب لوحده
            await PublishAsync(
                new CaseEventEnvelope("PledgeRejected", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new
                    {
                        CaseId = caseId,
                        ItemId = itemId,
                        PledgeId = pledgeId,
                        Status = "Rejected",
                        Reason = reason,
                        ItemName = itemName,
                        Quantity = quantity
                    }),
                RealtimeGroups.Donation(pledgeId));

            await PublishAsync(
                new CaseEventEnvelope("PledgeRejected", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new
                    {
                        CaseId = caseId,
                        ItemId = itemId,
                        PledgeId = pledgeId,
                        Status = "Rejected",
                        ItemName = itemName,
                        Quantity = quantity
                    }),
                RealtimeGroups.Case(caseId), RealtimeGroups.PublicCase(caseId), RealtimeGroups.Public);
        }

        // طابور دفع مجهول لمجموعة الحالة ونسختها العامة والحكيم.
        public Task NotifyDonationQueueChangedAsync(DonationQueueChangedDto queue) =>
            PublishAsync(
                new CaseEventEnvelope("DonationQueueChanged", queue.CaseId, DateTime.UtcNow, EnvelopeVersion,
                    new
                    {
                        CaseId = queue.CaseId,
                        Reason = queue.Reason,
                        QueueRequired = queue.QueueRequired,
                        TargetAmount = queue.TargetAmount,
                        RemainingAmount = queue.RemainingAmount,
                        QueueLength = queue.QueueLength,
                        HasActiveDonor = queue.HasActiveDonor,
                        ActiveExpiresAtUtc = queue.ActiveExpiresAtUtc,
                        IsAwaitingConfirmation = queue.IsAwaitingConfirmation,
                        IsCompleted = queue.IsCompleted,
                        SuggestedCaseId = queue.SuggestedCaseId,
                        SuggestedCaseTitle = queue.SuggestedCaseTitle,
                        Message = queue.Message,
                        TemporaryPaymentNotice = queue.TemporaryPaymentNotice
                    }),
                RealtimeGroups.Case(queue.CaseId), RealtimeGroups.PublicCase(queue.CaseId),
                RealtimeGroups.Public, RealtimeGroups.Role("Hakim"));

        public Task NotifyDonationQueueTurnStartedAsync(Guid userId, Guid caseId, DateTime? expiresAtUtc) =>
            PublishAsync(
                new CaseEventEnvelope("DonationQueueTurnStarted", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new
                    {
                        CaseId = caseId,
                        ExpiresAtUtc = expiresAtUtc,
                        Message = "دورك دلوقتي: عندك ٣ دقائق تكمل الدفع فيهم."
                    }),
                RealtimeGroups.User(userId));

        public Task NotifyCasePublishedAsync(Guid caseId, string title) =>
            PublishAsync(
                new CaseEventEnvelope("CasePublished", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, Title = title }),
                RealtimeGroups.Public);

        // نفس حدث النشر وصاحب الحالة معاه صراحة في مجموعته
        // الشخصية (هو في العامة أصلًا لو متصل، بس شاشته المفتوحة
        // على حالته لازم تعرف إنها اتنشرت حتى لو فلتر العامة)
        public Task NotifyCasePublishedAsync(Guid caseId, string title, Guid ownerId) =>
            PublishAsync(
                new CaseEventEnvelope("CasePublished", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, Title = title }),
                RealtimeGroups.Public, RealtimeGroups.User(ownerId));

        public Task NotifyCaseCreatedAsync(Guid caseId, string title, string status, string caseType, Guid createdBy) =>
            PublishAsync(
                new CaseEventEnvelope("CaseCreated", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, Title = title, Status = status, CaseType = caseType, CreatedBy = createdBy }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.Role("Researcher"),
                RealtimeGroups.User(createdBy));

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
                RealtimeGroups.Case(caseId), RealtimeGroups.Role("Hakim"));

        // الصورة الافتراضية اتغيرت: الرابط الجديد بيمشي للمجموعة عشان الكروت
        // المفتوحة تبدّل صورتها من غير ما تعيد الجلب.
        public Task NotifyCaseDefaultImageChangedAsync(Guid caseId, Guid attachmentId, string? defaultImageUrl) =>
            PublishAsync(
                new CaseEventEnvelope("CaseDefaultImageChanged", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, AttachmentId = attachmentId, DefaultImageUrl = defaultImageUrl }),
                RealtimeGroups.Case(caseId), RealtimeGroups.Role("Hakim"));

        // ترتيب الصور: مجموعة الحالة بترجع تجيب الترتيب الجديد، والحكيم بيشوف
        // نفس الحدث عشان شاشته تتحدث من غير ما يعيد الجلب.
        public Task NotifyCaseAttachmentsReorderedAsync(Guid caseId, IReadOnlyList<Guid> attachmentIds) =>
            PublishAsync(
                new CaseEventEnvelope("CaseAttachmentsReordered", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, AttachmentIds = attachmentIds }),
                RealtimeGroups.Case(caseId), RealtimeGroups.Role("Hakim"));

        public Task NotifyCaseAttachmentRemovedAsync(Guid caseId, Guid attachmentId) =>
            PublishAsync(
                new CaseEventEnvelope("CaseAttachmentRemoved", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, AttachmentId = attachmentId }),
                RealtimeGroups.Case(caseId), RealtimeGroups.Role("Hakim"));

        // معاه عنوان الحالة عشان الشريط الطاير يكتب «الحالة X بقت ...» من غير قراءة
        public Task NotifyCaseStatusChangedAsync(Guid caseId, string? from, string to, Guid? actorId, string? reason = null, string? title = null) =>
            NotifyCaseStatusChangedAsync(caseId, from, to, actorId, reason, title, ownerId: null);

        // صاحب الحالة في مجموعته الشخصية: شاشته المفتوحة على
        // حالته تتحدث حتى لو مش منضم لمجموعة الحالة
        public Task NotifyCaseStatusChangedAsync(Guid caseId, string? from, string to,
            Guid? actorId, string? reason = null, string? title = null, Guid? ownerId = null)
        {
            var groups = new List<string>
            {
                RealtimeGroups.Case(caseId),
                RealtimeGroups.Role("Hakim"),
                RealtimeGroups.Role("Researcher")
            };
            if (ownerId.HasValue)
                groups.Add(RealtimeGroups.User(ownerId.Value));

            return PublishAsync(
                new CaseEventEnvelope("CaseStatusChanged", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, From = from, To = to, ActorId = actorId, Reason = reason, Title = title }),
                groups.ToArray());
        }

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
        public async Task NotifyDonationVerifiedAsync(Guid? caseId, Guid donationId, decimal amount, decimal collectedAmount, Guid? donorId, string? donorName = null, string? caseTitle = null)
        {
            // تبرع الضيف مالوش مستخدم يتبعت له، فبتروح للحكيم ومجموعة الحالة بس
            var donorGroups = new List<string> { RealtimeGroups.Role("Hakim") };
            if (donorId.HasValue) donorGroups.Add(RealtimeGroups.User(donorId.Value));

            await PublishAsync(
                new CaseEventEnvelope("DonationVerified", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { DonationId = donationId, CaseId = caseId, Amount = amount, CollectedAmount = collectedAmount, DonorId = donorId, DonorName = donorName, Title = caseTitle }),
                donorGroups.ToArray());

            // نسخة من غير اسم/معرّف متبرع: مجموعة الحالة ومتابع التبرع بالكود
            var publicGroups = new List<string> { RealtimeGroups.Donation(donationId) };
            if (caseId.HasValue)
            {
                publicGroups.Add(RealtimeGroups.Case(caseId.Value));
                publicGroups.Add(RealtimeGroups.PublicCase(caseId.Value));
                // الرئيسية والقوائم: مبلغ الحالة اتغيّر عند الكل
                publicGroups.Add(RealtimeGroups.Public);
            }

            await PublishAsync(
                new CaseEventEnvelope("DonationVerified", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { DonationId = donationId, CaseId = caseId, Amount = amount, CollectedAmount = collectedAmount, Title = caseTitle }),
                publicGroups.ToArray());
        }

        // نفس تقسيم التعهد المرفوض: السبب للحكيم ولصاحب الطلب بس
        // (المسجل بحسابه، والضيف بمجموعة تتبع الكود)، ومجموعة الحالة
        // والعامة بياخدوا إشارة الرفض من غير السبب.
        public async Task NotifyDonationRejectedAsync(Guid? caseId, Guid donationId, string? reason, Guid? donorId, decimal amount = 0)
        {
            var donorGroups = new List<string> { RealtimeGroups.Role("Hakim") };
            if (donorId.HasValue) donorGroups.Add(RealtimeGroups.User(donorId.Value));

            await PublishAsync(
                new CaseEventEnvelope("DonationRejected", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { DonationId = donationId, CaseId = caseId, Reason = reason, Amount = amount, DonorId = donorId }),
                donorGroups.ToArray());

            // متتبع الكود هو صاحب الطلب نفسه، فبياخد السبب لوحده
            await PublishAsync(
                new CaseEventEnvelope("DonationRejected", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { DonationId = donationId, CaseId = caseId, Reason = reason, Amount = amount }),
                RealtimeGroups.Donation(donationId));

            if (caseId.HasValue)
            {
                await PublishAsync(
                    new CaseEventEnvelope("DonationRejected", caseId, DateTime.UtcNow, EnvelopeVersion,
                        new { DonationId = donationId, CaseId = caseId, Amount = amount }),
                    RealtimeGroups.Case(caseId.Value), RealtimeGroups.PublicCase(caseId.Value), RealtimeGroups.Public);
            }
        }

        // تبرع مالي جديد مستني مراجعة: الحكيم لازم يعرف بيه من غير ما يفتح الشاشة
        public Task NotifyDonationPendingCreatedAsync(Guid donationId, decimal amount, Guid? caseId, Guid? donorId)
        {
            var groups = new List<string> { RealtimeGroups.Role("Hakim"), RealtimeGroups.Donation(donationId) };
            // صاحب الطلب المسجل مستلم زي باقي أحداث التبرع: «أثري» على
            // جهاز تاني يتحدّث لحظيًا. الحمولة من غير معرّف أو اسم متبرع.
            if (donorId.HasValue) groups.Add(RealtimeGroups.User(donorId.Value));
            if (caseId.HasValue)
            {
                groups.Add(RealtimeGroups.Case(caseId.Value));
                groups.Add(RealtimeGroups.PublicCase(caseId.Value));
                // التعهدات زادت على الحالة: كروت الرئيسية والقوائم تتحدّث
                // لحظيًا عند الكل، من غير اسم أو معرّف متبرع في الحدث.
                groups.Add(RealtimeGroups.Public);
            }

            return PublishAsync(
                new CaseEventEnvelope("DonationPendingCreated", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, DonationId = donationId, Amount = amount, Status = "Pending" }),
                groups.ToArray());
        }

        // مجموعات انتقالات مراجعة طلب دفع واحد: الحكيم، وصاحب الطلب
        // لو مسجل، ومتابع التبرع بالكود (الضيف). مفيش مجموعة حالة
        // ولا عامة: التعليق وسببه شأن صاحب الطلب والحكيم بس.
        private static string[] DonationReviewGroups(Guid donationId, Guid? donorId)
        {
            var groups = new List<string>
            {
                RealtimeGroups.Role("Hakim"),
                RealtimeGroups.Donation(donationId)
            };
            if (donorId.HasValue) groups.Add(RealtimeGroups.User(donorId.Value));
            return groups.ToArray();
        }

        // تعليق الحكيم لطلب الدفع: إشارة بس، السبب والمهلة من REST
        // (الإشعار المحفوظ فيه السبب كامل لصاحب الطلب).
        public Task NotifyDonationSuspendedAsync(Guid? caseId, Guid donationId, Guid? donorId) =>
            PublishAsync(
                new CaseEventEnvelope("DonationSuspended", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { DonationId = donationId, CaseId = caseId, Status = "Pending", IsSuspended = true }),
                DonationReviewGroups(donationId, donorId));

        // إيصال اترفع (أول مرة أو إكمال بعد تعليق): الحكيم يعيد جلب
        // طابور المراجعة، وصاحب الطلب يعيد جلب «أثري»/التتبع.
        public Task NotifyDonationReceiptUploadedAsync(Guid? caseId, Guid donationId, Guid? donorId, bool resumedFromSuspension) =>
            PublishAsync(
                new CaseEventEnvelope("DonationReceiptUploaded", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new
                    {
                        DonationId = donationId,
                        CaseId = caseId,
                        Status = "Pending",
                        IsSuspended = false,
                        ResumedFromSuspension = resumedFromSuspension
                    }),
                DonationReviewGroups(donationId, donorId));

        // تمديد المهلة: حدث باسمه بدل إعادة استخدام
        // DonationPendingCreated اللي ما كانش بيوصل لصاحب الطلب أصلًا.
        public Task NotifyDonationDeadlineExtendedAsync(Guid? caseId, Guid donationId, Guid? donorId, bool isSuspended) =>
            PublishAsync(
                new CaseEventEnvelope("DonationDeadlineExtended", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { DonationId = donationId, CaseId = caseId, Status = "Pending", IsSuspended = isSuspended }),
                DonationReviewGroups(donationId, donorId));

        // مهلة الإكمال خلصت من غير رفع: الطلب رجع للحكيم يحسمه
        public Task NotifyDonationSuspensionReturnedAsync(Guid? caseId, Guid donationId, Guid? donorId) =>
            PublishAsync(
                new CaseEventEnvelope("DonationSuspensionReturned", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { DonationId = donationId, CaseId = caseId, Status = "Pending", IsSuspended = true }),
                DonationReviewGroups(donationId, donorId));

        // إثبات تسليم تعهد عيني: معرّفات بس، من غير صورة ولا اسم
        public Task NotifyPledgeProofSubmittedAsync(Guid pledgeId, Guid itemId, Guid donorId, string status) =>
            NotifyPledgeProofSubmittedAsync(pledgeId, itemId, donorId, status, caseId: null);

        public Task NotifyPledgeProofSubmittedAsync(Guid pledgeId, Guid itemId,
            Guid donorId, string status, Guid? caseId) =>
            PublishAsync(
                new CaseEventEnvelope("PledgeProofSubmitted", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { PledgeId = pledgeId, ItemId = itemId, CaseId = caseId, Status = status }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.User(donorId),
                RealtimeGroups.Donation(pledgeId));

        public async Task NotifyFundDonationCreatedAsync(Guid donationId, decimal amount, Guid? donorId)
        {
            var donorGroups = new List<string> { RealtimeGroups.Role("Hakim") };
            if (donorId.HasValue) donorGroups.Add(RealtimeGroups.User(donorId.Value));

            await PublishAsync(
                new CaseEventEnvelope("FundDonationCreated", null, DateTime.UtcNow, EnvelopeVersion,
                    new { DonationId = donationId, Amount = amount, DonorId = donorId }),
                donorGroups.ToArray());

            // متابع التبرع بالكود: من غير معرّف متبرع
            await PublishAsync(
                new CaseEventEnvelope("FundDonationCreated", null, DateTime.UtcNow, EnvelopeVersion,
                    new { DonationId = donationId, Amount = amount }),
                RealtimeGroups.Donation(donationId));
        }

        public Task NotifyNotificationCreatedAsync(Guid userId, Guid notificationId, string title, string message,
            string? type = null, string? eventKey = null, string? surfaceKey = null, Guid? caseId = null) =>
            PublishAsync(
                new CaseEventEnvelope("NotificationCreated", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new
                    {
                        NotificationId = notificationId,
                        UserId = userId,
                        Title = title,
                        Message = message,
                        Type = type,
                        EventKey = eventKey,
                        SurfaceKey = surfaceKey,
                        CaseId = caseId
                    }),
                RealtimeGroups.User(userId));

        // مزامنة بانر الرئيسية بين أجهزة نفس الحساب: إشارة بس
        // لمجموعة صاحب الحساب، والموبايل يعيد جلب الحالة من REST.
        public Task NotifyHomeBannerStateChangedAsync(Guid userId) =>
            PublishAsync(
                new CaseEventEnvelope("HomeBannerStateChanged", null, DateTime.UtcNow, EnvelopeVersion,
                    new { UserId = userId }),
                RealtimeGroups.User(userId));

        // تأكيد التسليم: اسم البند والكمية لكل اللي شايفين الحالة (مش بيانات شخصية)،
        // لكن DonorId بيفضل للحكيم وللمتبرع نفسه بس، عشان متسربش معرّف متبرع
        // لمجموعة الحالة زي ما كان بيحصل قبل كده.
        public async Task NotifyDeliveryConfirmedAsync(Guid caseId, Guid itemId, int quantity, Guid donorId, string? itemName = null)
        {
            await PublishAsync(
                new CaseEventEnvelope("DeliveryConfirmed", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, ItemId = itemId, Quantity = quantity, DonorId = donorId, ItemName = itemName }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.User(donorId));

            await PublishAsync(
                new CaseEventEnvelope("DeliveryConfirmed", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, ItemId = itemId, Quantity = quantity, ItemName = itemName }),
                RealtimeGroups.Case(caseId), RealtimeGroups.PublicCase(caseId), RealtimeGroups.Public);
        }

        // نفس تأكيد التسليم بس نسخة العامة بتروح لمتابع التعهد
        // بالكود كمان، زي القبول والرفض والإلغاء بالظبط.
        public async Task NotifyDeliveryConfirmedAsync(Guid caseId, Guid itemId, int quantity,
            Guid donorId, string? itemName, Guid pledgeId)
        {
            await PublishAsync(
                new CaseEventEnvelope("DeliveryConfirmed", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, ItemId = itemId, PledgeId = pledgeId, Quantity = quantity, DonorId = donorId, ItemName = itemName }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.User(donorId));

            await PublishAsync(
                new CaseEventEnvelope("DeliveryConfirmed", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, ItemId = itemId, PledgeId = pledgeId, Quantity = quantity, ItemName = itemName }),
                RealtimeGroups.Case(caseId), RealtimeGroups.PublicCase(caseId),
                RealtimeGroups.Donation(pledgeId), RealtimeGroups.Public);
        }

        // هوية اترفعت ومستنية مراجعة: الحكيم وصاحبها، معرّف وحالة بس
        public Task NotifyIdentitySubmittedAsync(Guid userId, string status) =>
            PublishAsync(
                new CaseEventEnvelope("IdentitySubmitted", null, DateTime.UtcNow, EnvelopeVersion,
                    new { UserId = userId, Status = status }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.User(userId));

        public Task NotifyIdentityReviewedAsync(Guid userId, string status, bool approved) =>
            PublishAsync(
                new CaseEventEnvelope("IdentityReviewed", null, DateTime.UtcNow, EnvelopeVersion,
                    new { UserId = userId, Status = status, Approved = approved }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.User(userId));

        // تغيير حساب: الحكيم وصاحب الحساب، نوع التغيير بس من غير بيانات
        public Task NotifyUserUpdatedAsync(Guid userId, string change) =>
            PublishAsync(
                new CaseEventEnvelope("UserUpdated", null, DateTime.UtcNow, EnvelopeVersion,
                    new { UserId = userId, Change = change }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.User(userId));

        // إعداد إداري اتغير: المفتاح بس، وباقي الحكما يعيدوا التحميل.
        // المفاتيح اللي بتتعرض للعامة (واتساب الدعم، اسم القرية
        // واللجنة، مفاتيح استقبال الشكاوى والبلاغات، قنوات الدفع)
        // إشارتها بتروح للعامة كمان: التطبيق المفتوح عند زائر لازم
        // يعيد جلب الإعدادات العامة وقنوات الدفع من غير ما يقفل
        // ويفتح. المفتاح بس في الحدث، القيمة من REST.
        public Task NotifyAppSettingChangedAsync(string key)
        {
            var groups = new List<string> { RealtimeGroups.Role("Hakim") };
            if (IsPublicSettingKey(key))
                groups.Add(RealtimeGroups.Public);

            return PublishAsync(
                new CaseEventEnvelope("AppSettingChanged", null, DateTime.UtcNow, EnvelopeVersion,
                    new { Key = key }),
                groups.ToArray());
        }

        private static bool IsPublicSettingKey(string key) =>
            key == AppSettingKeys.CaseReportsEnabled
            || AppSettingKeys.PublicSettingsKeys().Contains(key);

        // سطر أخطاء جديد: تصنيف وكود حالة بس للحكيم، الشاشة تعيد التحميل
        public Task NotifyErrorLogCreatedAsync(string category, int statusCode) =>
            PublishAsync(
                new CaseEventEnvelope("ErrorLogCreated", null, DateTime.UtcNow, EnvelopeVersion,
                    new { Category = category, StatusCode = statusCode }),
                RealtimeGroups.Role("Hakim"));

        // إشارة إعادة جلب حالة/قوائم: مجموعة الحالة والحكيم
        // والباحث دايمًا، ونسخة العامة والزائر المتابع بس لو
        // الحالة كانت أو بقت ظاهرة للعامة (قرار المستدعي اللي
        // شايف الحالة قبل/بعد التغيير). معرّف ونوع تغيير بس.
        public Task NotifyCaseChangedAsync(Guid caseId, string change, bool includePublic)
        {
            var groups = new List<string>
            {
                RealtimeGroups.Case(caseId),
                RealtimeGroups.Role("Hakim"),
                RealtimeGroups.Role("Researcher")
            };
            if (includePublic)
            {
                groups.Add(RealtimeGroups.PublicCase(caseId));
                groups.Add(RealtimeGroups.Public);
            }

            return PublishAsync(
                new CaseEventEnvelope("CaseChanged", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId, Change = change }),
                groups.ToArray());
        }

        // بلاغ «بلّغ عن حالة»: للحكيم بس، معرّف وحالة بس
        public Task NotifyCaseNeedReportCreatedAsync(Guid reportId, string status) =>
            PublishAsync(
                new CaseEventEnvelope("CaseNeedReportCreated", null, DateTime.UtcNow, EnvelopeVersion,
                    new { ReportId = reportId, Status = status }),
                RealtimeGroups.Role("Hakim"));

        public Task NotifyCaseNeedReportStatusChangedAsync(Guid reportId, string status) =>
            PublishAsync(
                new CaseEventEnvelope("CaseNeedReportStatusChanged", null, DateTime.UtcNow, EnvelopeVersion,
                    new { ReportId = reportId, Status = status }),
                RealtimeGroups.Role("Hakim"));

        // شكاوى واقتراحات: للحكيم بس، معرّف ونوع وحالة بس
        public Task NotifyFeedbackMessageCreatedAsync(Guid feedbackId, string type, string status) =>
            PublishAsync(
                new CaseEventEnvelope("FeedbackMessageCreated", null, DateTime.UtcNow, EnvelopeVersion,
                    new { FeedbackId = feedbackId, Type = type, Status = status }),
                RealtimeGroups.Role("Hakim"));

        public Task NotifyFeedbackMessageStatusChangedAsync(Guid feedbackId, string status) =>
            PublishAsync(
                new CaseEventEnvelope("FeedbackMessageStatusChanged", null, DateTime.UtcNow, EnvelopeVersion,
                    new { FeedbackId = feedbackId, Status = status }),
                RealtimeGroups.Role("Hakim"));

        // قنوات دفع: إشارة عامة من غير بيانات قناة (أرقام/روابط
        // القنوات من REST بس)
        public Task NotifyTransferMethodsChangedAsync() =>
            PublishAsync(
                new CaseEventEnvelope("TransferMethodsChanged", null, DateTime.UtcNow, EnvelopeVersion,
                    new { }),
                RealtimeGroups.Public, RealtimeGroups.Role("Hakim"));

        // ملحوظة حالة داخلية: مجموعة الحالة والحكيم والباحث بس
        public Task NotifyCaseNoteAddedAsync(Guid caseId) =>
            PublishAsync(
                new CaseEventEnvelope("CaseNoteAdded", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { CaseId = caseId }),
                RealtimeGroups.Case(caseId), RealtimeGroups.Role("Hakim"),
                RealtimeGroups.Role("Researcher"));

        // بيان إصدار: إشارة عامة بالقناة والمنصة بس
        public Task NotifyAppReleaseChangedAsync(string channel, string platform) =>
            PublishAsync(
                new CaseEventEnvelope("AppReleaseChanged", null, DateTime.UtcNow, EnvelopeVersion,
                    new { Channel = channel, Platform = platform }),
                RealtimeGroups.Public);

        // حسم فائض بالاسترداد: نفس مجموعات مراجعة طلب الدفع
        public Task NotifySurplusRedirectedAsync(Guid? caseId, Guid donationId, Guid? donorId) =>
            PublishAsync(
                new CaseEventEnvelope("SurplusRedirected", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { DonationId = donationId, CaseId = caseId, Resolution = "Redirected" }),
                DonationReviewGroups(donationId, donorId));

        public Task NotifySurplusRefundRequestedAsync(Guid? caseId, Guid donationId, Guid? donorId) =>
            PublishAsync(
                new CaseEventEnvelope("SurplusRefundRequested", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { DonationId = donationId, CaseId = caseId, Resolution = "RefundRequested" }),
                DonationReviewGroups(donationId, donorId));

        public Task NotifySurplusRefundedAsync(Guid? caseId, Guid donationId, Guid? donorId) =>
            PublishAsync(
                new CaseEventEnvelope("SurplusRefunded", caseId, DateTime.UtcNow, EnvelopeVersion,
                    new { DonationId = donationId, CaseId = caseId, Resolution = "Refunded" }),
                DonationReviewGroups(donationId, donorId));

        // طلبات تسجيل واسترداد كلمة سر: معرّفات وقرار بس
        public Task NotifyRegistrationRequestCreatedAsync(Guid userId) =>
            PublishAsync(
                new CaseEventEnvelope("RegistrationRequestCreated", null, DateTime.UtcNow, EnvelopeVersion,
                    new { UserId = userId, Status = "PendingApproval" }),
                RealtimeGroups.Role("Hakim"));

        public Task NotifyRegistrationRequestReviewedAsync(Guid userId, bool approved) =>
            PublishAsync(
                new CaseEventEnvelope("RegistrationRequestReviewed", null, DateTime.UtcNow, EnvelopeVersion,
                    new { UserId = userId, Approved = approved }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.User(userId));

        public Task NotifyPasswordResetRequestCreatedAsync(Guid requestId, Guid userId) =>
            PublishAsync(
                new CaseEventEnvelope("PasswordResetRequestCreated", null, DateTime.UtcNow, EnvelopeVersion,
                    new { RequestId = requestId, UserId = userId }),
                RealtimeGroups.Role("Hakim"));

        public Task NotifyPasswordResetRequestReviewedAsync(Guid requestId, Guid userId, bool approved) =>
            PublishAsync(
                new CaseEventEnvelope("PasswordResetRequestReviewed", null, DateTime.UtcNow, EnvelopeVersion,
                    new { RequestId = requestId, UserId = userId, Approved = approved }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.User(userId));

        // مزامنة قراءة الإشعارات بين أجهزة نفس الحساب: إشارة بس
        public Task NotifyNotificationReadChangedAsync(Guid userId, Guid? notificationId) =>
            PublishAsync(
                new CaseEventEnvelope("NotificationReadChanged", null, DateTime.UtcNow, EnvelopeVersion,
                    new { UserId = userId, NotificationId = notificationId, All = notificationId is null }),
                RealtimeGroups.User(userId));

        // نقاط/مستوى: إشارة لصاحب الحساب والحكيم، من غير عدد
        public Task NotifyPointsUpdatedAsync(Guid userId) =>
            PublishAsync(
                new CaseEventEnvelope("PointsUpdated", null, DateTime.UtcNow, EnvelopeVersion,
                    new { UserId = userId }),
                RealtimeGroups.Role("Hakim"), RealtimeGroups.User(userId));

        // تفضيلات إشعارات: مزامنة بين أجهزة نفس الحساب، إشارة بس
        public Task NotifyNotificationPreferencesChangedAsync(Guid userId) =>
            PublishAsync(
                new CaseEventEnvelope("NotificationPreferencesChanged", null, DateTime.UtcNow, EnvelopeVersion,
                    new { UserId = userId }),
                RealtimeGroups.User(userId));

        // تغيير أمان: لصاحب الحساب بس
        public Task NotifyAccountSecurityChangedAsync(Guid userId, string change) =>
            PublishAsync(
                new CaseEventEnvelope("AccountSecurityChanged", null, DateTime.UtcNow, EnvelopeVersion,
                    new { UserId = userId, Change = change }),
                RealtimeGroups.User(userId));

        public async Task NotifyVillageStatsUpdatedAsync()
        {
            var stats = await _mediator.Send(new GetVillageStatsQuery());
            var payload = stats.Data ?? new VillageStatsResponseDto();

            // إحصائيات عامة مجمّعة: لكل اتصال بما فيه الزائر
            await PublishAsync(
                new CaseEventEnvelope("VillageStatsUpdated", null, DateTime.UtcNow, EnvelopeVersion, payload),
                RealtimeGroups.Public);
        }
    }
}

