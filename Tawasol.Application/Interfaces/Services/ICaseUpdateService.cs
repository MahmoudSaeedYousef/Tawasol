using System;
using System.Threading.Tasks;
using Tawasol.Application.Common.Realtime;

namespace Tawasol.Application.Interfaces.Services
{
    public interface ICaseUpdateService
    {
        // القناة الوحيدة للبث: غلاف + مجموعات مستهدفة
        Task PublishAsync(CaseEventEnvelope envelope, params string[] groups);
        // الحالة اللي اكتملت (بنودها اتسلمت أو التحصيل وصل الهدف) — الحدث بيقول Fulfilled مش Closed
        Task NotifyCaseFulfilledAsync(Guid caseId, DateTime fulfilledAt);
        Task NotifyPledgeCreatedAsync(Guid caseId, Guid itemId, Guid donorId);
        Task NotifyPledgeCancelledAsync(Guid caseId, Guid itemId, Guid donorId);
        // اسم المتبرع واسم البند والكمية: بيتبعتوا للحكيم وللمتبرع نفسه بس،
        // ومش بيروحوا لمجموعة الحالة.
        Task NotifyPledgeAcceptedAsync(Guid caseId, Guid itemId, Guid pledgeId, Guid donorId, string? donorName = null, string? itemName = null, int quantity = 0);
        Task NotifyPledgeRejectedAsync(Guid caseId, Guid itemId, Guid pledgeId, Guid donorId);
        Task NotifyVillageStatsUpdatedAsync();
        Task NotifyCaseCreatedAsync(Guid caseId, string title, string status, string caseType, Guid createdBy);
        Task NotifyCaseUpdatedAsync(Guid caseId, string title, string? description);
        Task NotifyCaseAttachmentAddedAsync(Guid caseId, Guid attachmentId, string url, string fileName, string contentType, DateTime uploadDate);
        Task NotifyCaseAttachmentRemovedAsync(Guid caseId, Guid attachmentId);
        Task NotifyCaseStatusChangedAsync(Guid caseId, string? from, string to, Guid? actorId, string? reason = null);

        // لحظة نشر الحالة: بتروح لكل المستخدمين المسجّلين، ومفيش فيها أي بيانات
        // شخصية، عشان كل الناس تعرف إن فيه حالة جديدة نزلت.
        Task NotifyCasePublishedAsync(Guid caseId, string title);
        Task NotifyCaseReportSubmittedAsync(Guid caseId, Guid reportId, bool isUrgent, int photoCount, DateTime createdAt);
        Task NotifyCaseResearchRequestedAsync(Guid caseId, Guid requestedBy);
        // اسم المتبرع زي التعهد: للحكيم وللمتبرع بس.
        Task NotifyDonationVerifiedAsync(Guid? caseId, Guid donationId, decimal amount, decimal collectedAmount, Guid donorId, string? donorName = null);
        Task NotifyDonationRejectedAsync(Guid? caseId, Guid donationId, string? reason, Guid donorId);
        Task NotifyFundDonationCreatedAsync(Guid donationId, decimal amount, Guid donorId);
        Task NotifyDonationPendingCreatedAsync(Guid donationId, decimal amount, Guid? caseId, Guid donorId);
        Task NotifyDeliveryConfirmedAsync(Guid caseId, Guid itemId, int quantity, Guid donorId);
        Task NotifyNotificationCreatedAsync(Guid userId, Guid notificationId, string title, string message);
    }
}
