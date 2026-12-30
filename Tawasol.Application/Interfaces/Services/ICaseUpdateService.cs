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
        Task NotifyPledgeCreatedAsync(Guid caseId, Guid itemId, Guid donorId, string? donorName = null, string? itemName = null, int quantity = 0, bool isAnonymous = false, Guid? pledgeId = null);
        // PledgeId واسم البند والكمية للكل، وDonorId للحكيم وللمتعهد نفسه بس.
        // reason موجود بس في إلغاء الحكيم للمقبول، وبيروح للحكيم وللمتعهد
        // نفسه بس — مش لمجموعة الحالة.
        Task NotifyPledgeCancelledAsync(Guid caseId, Guid itemId, Guid pledgeId, Guid donorId, string? itemName = null, int quantity = 0, string? reason = null);
        // اسم المتبرع واسم البند والكمية: بيتبعتوا للحكيم وللمتبرع نفسه بس،
        // ومش بيروحوا لمجموعة الحالة.
        Task NotifyPledgeAcceptedAsync(Guid caseId, Guid itemId, Guid pledgeId, Guid donorId, string? donorName = null, string? itemName = null, int quantity = 0);
        // رفض التعهد: السبب للحكيم ولصاحب التعهد بس (المسجل بحسابه،
        // والضيف بمجموعة تتبع الكود)، ومجموعة الحالة والعامة بياخدوا
        // إشارة الرفض من غير السبب (نفس تقسيم DonationRejected).
        // اسم البند والكمية في كل النسخ، مفيش فيهم بيانات شخصية.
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

        // فحص التحديث اللحظي الشامل (2026-12-29): أحداث إشارة بس
        // بمعرّفات وحالة/نوع التغيير، والحقيقة من REST. التنفيذ
        // الافتراضي فاضي زي أحداث #84 عشان الـfakes ما تتكسرش.

        // تغيير على حالة ما كانش ليه إشارة توصل لكل الشاشات المفتوحة
        // (تفاصيل/نشر/حجب/استعجال/مرفقات/ملحوظة/حذف/حالة): إشارة
        // إعادة جلب للحالة والقوائم. includePublic بس لو الحالة كانت
        // أو بقت ظاهرة للعامة، عشان حالة غير منشورة ما تتسربش حتى
        // بمعرّفها للي مالوش حق يشوفها. change نوع التغيير بس.
        Task NotifyCaseChangedAsync(Guid caseId, string change, bool includePublic)
            => Task.CompletedTask;

        // بلاغ «بلّغ عن حالة» وصل/اتغيرت حالته: للحكيم بس، معرّف
        // وحالة بس — الاسم والرقم ووصف الاحتياج ما يطلعوش في حدث.
        // الإشارة صامتة (إعادة جلب القائمة والعدّاد)، مش إشعار فوري.
        Task NotifyCaseNeedReportCreatedAsync(Guid reportId, string status)
            => Task.CompletedTask;
        Task NotifyCaseNeedReportStatusChangedAsync(Guid reportId, string status)
            => Task.CompletedTask;

        // شكوى/اقتراح وصل/اتغيرت حالته: للحكيم بس، معرّف ونوع
        // وحالة بس — نص الرسالة ورقم التواصل وكود التتبع برّه الحدث.
        Task NotifyFeedbackMessageCreatedAsync(Guid feedbackId, string type, string status)
            => Task.CompletedTask;
        Task NotifyFeedbackMessageStatusChangedAsync(Guid feedbackId, string status)
            => Task.CompletedTask;

        // قنوات الدفع اتغيرت (إضافة/تعديل/تفعيل/إيقاف): إشارة
        // عامة من غير أي بيانات قناة، وشاشة التبرع المفتوحة تعيد
        // جلب القنوات من REST. اسم مستقل عن AppSettingChanged عشان
        // العميل يفرّقها عن مفاتيح الإعدادات العامة.
        Task NotifyTransferMethodsChangedAsync()
            => Task.CompletedTask;

        // ملحوظة داخلية على حالة: إشارة لتايم لاين الحالة عند
        // الحكيم والباحث، ونص الملحوظة ما يطلعش في الحدث.
        Task NotifyCaseNoteAddedAsync(Guid caseId)
            => Task.CompletedTask;

        // بيان إصدار التطبيق اتنشر/اتوقف/اتفرض: إشارة عامة لكل
        // اتصال (البيان نفسه عام) بالقناة والمنصة بس، والتطبيق
        // المفتوح يعيد جلب البيان من REST بدل ما يستنى فتحه الجاي.
        Task NotifyAppReleaseChangedAsync(string channel, string platform)
            => Task.CompletedTask;

        // حسم فائض بطلب استرداد أو تأكيد الاسترداد: نفس مجموعات
        // مراجعة طلب الدفع (الحكيم وصاحب الطلب ومتابع الكود)،
        // معرّفات وحالة الحسم بس من غير مبلغ.
        Task NotifySurplusRedirectedAsync(Guid? caseId, Guid donationId, Guid? donorId)
            => Task.CompletedTask;
        Task NotifySurplusRefundRequestedAsync(Guid? caseId, Guid donationId, Guid? donorId)
            => Task.CompletedTask;
        Task NotifySurplusRefundedAsync(Guid? caseId, Guid donationId, Guid? donorId)
            => Task.CompletedTask;

        // طلب تسجيل وصل للحكيم/اتحسم: معرّف وقرار بس، من غير اسم
        // أو رقم أو سبب رفض. الحسم بيروح لصاحبه كمان.
        Task NotifyRegistrationRequestCreatedAsync(Guid userId)
            => Task.CompletedTask;
        Task NotifyRegistrationRequestReviewedAsync(Guid userId, bool approved)
            => Task.CompletedTask;

        // طلب استرداد كلمة سر وصل/اتحسم: معرّفات وقرار بس — الرابط
        // والسبب ما يطلعوش في حدث أبدًا. الحسم بيروح لصاحبه كمان.
        Task NotifyPasswordResetRequestCreatedAsync(Guid requestId, Guid userId)
            => Task.CompletedTask;
        Task NotifyPasswordResetRequestReviewedAsync(Guid requestId, Guid userId, bool approved)
            => Task.CompletedTask;

        // إشعارات اتعلّمت مقروءة على جهاز: إشارة لباقي أجهزة نفس
        // الحساب تعيد جلب القائمة والبادج. notificationId فاضي
        // يعني الكل اتعلّم مقروء.
        Task NotifyNotificationReadChangedAsync(Guid userId, Guid? notificationId)
            => Task.CompletedTask;

        // نقاط اتمنحت (ومستوى الحساب ممكن يكون اتغير معاها):
        // إشارة لصاحب الحساب والحكيم يعيدوا جلب البروفايل/القائمة،
        // من غير عدد النقاط في الحدث.
        Task NotifyPointsUpdatedAsync(Guid userId)
            => Task.CompletedTask;

        // تفضيلات إشعارات اتغيرت على جهاز: إشارة لباقي أجهزة
        // نفس الحساب تعيد جلب التفضيلات، من غير قيمها في الحدث.
        Task NotifyNotificationPreferencesChangedAsync(Guid userId)
            => Task.CompletedTask;

        // تغيير أمان على الحساب (كلمة سر اتغيرت/اتعينت من رابط
        // استرداد): لصاحب الحساب بس عشان باقي أجهزته تعيد التحقق،
        // والحكيم مالوش دعوة بتوقيت تغيير كلمة سر حد.
        Task NotifyAccountSecurityChangedAsync(Guid userId, string change)
            => Task.CompletedTask;

        // تأكيد تسليم بمعرّف التعهد: متابع التعهد بالكود لازم
        // توصله الإشارة زي القبول والرفض والإلغاء. الافتراضي
        // بيحوّل للنسخة القديمة عشان الـfakes ما تتكسرش.
        Task NotifyDeliveryConfirmedAsync(Guid caseId, Guid itemId, int quantity,
            Guid donorId, string? itemName, Guid pledgeId) =>
            NotifyDeliveryConfirmedAsync(caseId, itemId, quantity, donorId, itemName);

        // صاحب الحالة لازم توصله أحداث حالته على شاشته المفتوحة
        // حتى لو مش منضم لمجموعة الحالة: نفس الحدث بيروح لمجموعته
        // الشخصية كمان. الافتراضي بيحوّل للنسخ القديمة.
        Task NotifyCasePublishedAsync(Guid caseId, string title, Guid ownerId) =>
            NotifyCasePublishedAsync(caseId, title);
        Task NotifyCaseStatusChangedAsync(Guid caseId, string? from, string to,
            Guid? actorId, string? reason = null, string? title = null, Guid? ownerId = null) =>
            NotifyCaseStatusChangedAsync(caseId, from, to, actorId, reason, title);

        // إثبات تسليم بمعرّف الحالة في الغلاف والبيانات، عشان
        // شاشة الحالة تعرف الحدث يخصها من غير جلب التعهد.
        Task NotifyPledgeProofSubmittedAsync(Guid pledgeId, Guid itemId,
            Guid donorId, string status, Guid? caseId) =>
            NotifyPledgeProofSubmittedAsync(pledgeId, itemId, donorId, status);
    }
}

