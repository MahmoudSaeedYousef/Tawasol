using System;
using System.Threading.Tasks;
using Tawasol.Application.Common.Realtime;
using Tawasol.Application.DTOs.Donations;

namespace Tawasol.Application.Interfaces.Services
{
    public interface ICaseUpdateService
    {
        // القناة الوحيدة للبث: غلاف + مجموعات مستهدفة
        Task PublishAsync(CaseEventEnvelope envelope, params string[] groups);
        // الحالة اللي اكتملت (بنودها اتسلمت أو التحصيل وصل الهدف) — الحدث بيقول Fulfilled مش Closed
        Task NotifyCaseFulfilledAsync(Guid caseId, DateTime fulfilledAt, string? title = null);
        // الحالة غطّت هدفها بالتعهدات ولسه مستنية تأكيد الحكيم على التحويلات.
        // مفيش بيانات شخصية: الحالة والمتعهد بيه والهدف بس.
        Task NotifyCaseAwaitingConfirmationAsync(Guid caseId, decimal pledgedAmount, decimal targetAmount, string? title = null);
        // تعهد عيني جديد: الاسم الحقيقي للحكيم وللمتعهد، والاسم البديل (لو مخفي)
        // لمجموعة الحالة، ومعاهم اسم البند والكمية عشان الشريط الطاير.
        Task NotifyPledgeCreatedAsync(Guid caseId, Guid itemId, Guid donorId, string? donorName = null, string? itemName = null, int quantity = 0, bool isAnonymous = false);
        // PledgeId واسم البند والكمية للكل، وDonorId للحكيم وللمتعهد نفسه بس.
        // reason موجود بس في إلغاء الحكيم للمقبول، وبيروح للحكيم وللمتعهد
        // نفسه بس — مش لمجموعة الحالة.
        Task NotifyPledgeCancelledAsync(Guid caseId, Guid itemId, Guid pledgeId, Guid donorId, string? itemName = null, int quantity = 0, string? reason = null);
        // اسم المتبرع واسم البند والكمية: بيتبعتوا للحكيم وللمتبرع نفسه بس،
        // ومش بيروحوا لمجموعة الحالة.
        Task NotifyPledgeAcceptedAsync(Guid caseId, Guid itemId, Guid pledgeId, Guid donorId, string? donorName = null, string? itemName = null, int quantity = 0);
        // رفض التعهد: DonorId والسبب للحكيم وللمتعهد نفسه، ومجموعة الحالة بتاخد
        // السبب من غير أي معرّف للشخص (نفس تقسيم DonationRejected).
        // اسم البند والكمية مع السبب: بيتنفعوا في النسختين، مفيش فيهم بيانات شخصية.
        Task NotifyPledgeRejectedAsync(Guid caseId, Guid itemId, Guid pledgeId, Guid donorId, string? reason = null, string? itemName = null, int quantity = 0);
        Task NotifyVillageStatsUpdatedAsync();
        Task NotifyCaseCreatedAsync(Guid caseId, string title, string status, string caseType, Guid createdBy);
        Task NotifyCaseUpdatedAsync(Guid caseId, string title, string? description);
        Task NotifyCaseAttachmentAddedAsync(Guid caseId, Guid attachmentId, string url, string fileName, string contentType, DateTime uploadDate);
        Task NotifyCaseAttachmentRemovedAsync(Guid caseId, Guid attachmentId);
        // ترتيب صور الحالة اتغير: الترتيب الجديد بمعرّفات المرفقات
        Task NotifyCaseAttachmentsReorderedAsync(Guid caseId, IReadOnlyList<Guid> attachmentIds);
        // الصورة الافتراضية اللي بتظهر للحالة من برا اتغيرت
        Task NotifyCaseDefaultImageChangedAsync(Guid caseId, Guid attachmentId, string? defaultImageUrl);
        Task NotifyCaseStatusChangedAsync(Guid caseId, string? from, string to, Guid? actorId, string? reason = null, string? title = null);

        // لحظة نشر الحالة: حدث عام آمن بيروح لكل اتصال بما فيه الزائر،
        // ومفيش فيه أي بيانات شخصية، عشان كل الناس تعرف إن فيه حالة جديدة.
        Task NotifyCasePublishedAsync(Guid caseId, string title);
        Task NotifyCaseReportSubmittedAsync(Guid caseId, Guid reportId, bool isUrgent, int photoCount, DateTime createdAt);
        Task NotifyCaseResearchRequestedAsync(Guid caseId, Guid requestedBy);
        // اسم المتبرع زي التعهد: للحكيم وللمتبرع بس.
        Task NotifyDonationVerifiedAsync(Guid? caseId, Guid donationId, decimal amount, decimal collectedAmount, Guid? donorId, string? donorName = null, string? caseTitle = null);
        Task NotifyDonationRejectedAsync(Guid? caseId, Guid donationId, string? reason, Guid? donorId, decimal amount = 0);
        Task NotifyFundDonationCreatedAsync(Guid donationId, decimal amount, Guid? donorId);
        Task NotifyDonationPendingCreatedAsync(Guid donationId, decimal amount, Guid? caseId, Guid? donorId);

        // انتقالات مراجعة طلب الدفع اللي الحالة فيها بتفضل Pending
        // (تعليق/رفع إيصال/تمديد/رجوع بعد مهلة الإكمال): إشارة بس
        // بمعرّفات وحالة التعليق، من غير سبب أو مبلغ أو معرّف متبرع،
        // والحقيقة من REST. بتروح للحكيم ولصاحب الطلب ولمتابع التبرع
        // بالكود بس، مش لمجموعة الحالة ولا العامة: أرقام الحالة ما
        // اتغيرتش فمفيش حاجة تخص باقي الناس. التنفيذ الافتراضي فاضي
        // زي أحداث الطابور، عشان الـfakes في التيستس ما تتكسرش.
        Task NotifyDonationSuspendedAsync(Guid? caseId, Guid donationId, Guid? donorId)
            => Task.CompletedTask;
        // resumedFromSuspension: الرفع ده إكمال بعد تعليق، مش أول إيصال
        Task NotifyDonationReceiptUploadedAsync(Guid? caseId, Guid donationId, Guid? donorId, bool resumedFromSuspension)
            => Task.CompletedTask;
        Task NotifyDonationDeadlineExtendedAsync(Guid? caseId, Guid donationId, Guid? donorId, bool isSuspended)
            => Task.CompletedTask;
        // مهلة الإكمال خلصت والطلب رجع للحكيم يحسمه (رفض/تمديد)
        Task NotifyDonationSuspensionReturnedAsync(Guid? caseId, Guid donationId, Guid? donorId)
            => Task.CompletedTask;
        // إثبات تسليم تعهد عيني وصل ومستني تأكيد الحكيم: نفس الإشارة
        Task NotifyPledgeProofSubmittedAsync(Guid pledgeId, Guid itemId, Guid donorId, string status)
            => Task.CompletedTask;
        // طابور دفع حالة اتغير: أعداد ومبالغ وحالة مجهولة بس.
        Task NotifyDonationQueueChangedAsync(DonationQueueChangedDto queue) => Task.CompletedTask;
        // جه دور متبرع مسجل: حدث شخصي لصاحبه بس بميعاد نهاية دوره.
        Task NotifyDonationQueueTurnStartedAsync(Guid userId, Guid caseId, DateTime? expiresAtUtc)
            => Task.CompletedTask;
        // اسم البند للشريط الطاير، و DonorId بيفضل للحكيم وللمتبرع بس.
        Task NotifyDeliveryConfirmedAsync(Guid caseId, Guid itemId, int quantity, Guid donorId, string? itemName = null);
        // إشعار محفوظ جديد لصاحبه بس، ومعاه هوية الواقعة الثابتة
        // (type/eventKey) ومفتاح بانر الرئيسية لنفس الحدث لو موجود
        // (surfaceKey)، عشان الموبايل يقمع تكرار البادج مع البانر
        // والشريط لنفس الحدث بس، وما يكتمش حدث مختلف.
        Task NotifyNotificationCreatedAsync(Guid userId, Guid notificationId, string title, string message,
            string? type = null, string? eventKey = null, string? surfaceKey = null, Guid? caseId = null);

        // حالة بانر الرئيسية اتغيرت على جهاز من أجهزة الحساب:
        // إشارة إعادة جلب لباقي أجهزة نفس الحساب، معرّف بس.
        Task NotifyHomeBannerStateChangedAsync(Guid userId) => Task.CompletedTask;

        // أحداث إدارية/هوية: معرّفات وحالة بس، والموبايل يعيد التحميل.
        // الهوية: الحكيم وصاحبها بس. مفيش صورة ولا سبب رفض في الحدث.
        Task NotifyIdentitySubmittedAsync(Guid userId, string status);
        Task NotifyIdentityReviewedAsync(Guid userId, string status, bool approved);
        // تغيير على حساب مستخدم (دور/تفعيل/تعطيل/تعديل/حذف): الحكيم وصاحب الحساب.
        Task NotifyUserUpdatedAsync(Guid userId, string change);
        // إعداد إداري اتغير: باقي الحكما يعيدوا تحميل شاشة الإعدادات.
        Task NotifyAppSettingChangedAsync(string key);
        // سطر جديد في سجل الأخطاء: تصنيف وكود حالة بس، من غير مسار أو رسالة.
        Task NotifyErrorLogCreatedAsync(string category, int statusCode);
    }
}
