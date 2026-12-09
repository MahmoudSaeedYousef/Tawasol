using System;
using System.Threading.Tasks;
using Tawasol.Application.Common.Realtime;

namespace Tawasol.Application.Interfaces.Services
{
    public interface ICaseUpdateService
    {
        // القناة الوحيدة للبث: غلاف + مجموعات مستهدفة
        Task PublishAsync(CaseEventEnvelope envelope, params string[] groups);
        Task NotifyCaseClosedAsync(Guid caseId);
        Task NotifyPledgeCreatedAsync(Guid caseId, Guid itemId, Guid donorId);
        Task NotifyPledgeCancelledAsync(Guid caseId, Guid itemId, Guid donorId);
        Task NotifyPledgeAcceptedAsync(Guid caseId, Guid itemId, Guid pledgeId, Guid donorId);
        Task NotifyPledgeRejectedAsync(Guid caseId, Guid itemId, Guid pledgeId, Guid donorId);
        Task NotifyVillageStatsUpdatedAsync();
        Task NotifyCaseCreatedAsync(Guid caseId, string title, string status, string caseType, Guid createdBy);
        Task NotifyCaseUpdatedAsync(Guid caseId, string title, string? description);
        Task NotifyCaseAttachmentAddedAsync(Guid caseId, Guid attachmentId, string url, string fileName, string contentType, DateTime uploadDate);
        Task NotifyCaseAttachmentRemovedAsync(Guid caseId, Guid attachmentId);
        Task NotifyCaseStatusChangedAsync(Guid caseId, string? from, string to, Guid? actorId, string? reason = null);
        Task NotifyCaseReportSubmittedAsync(Guid caseId, Guid reportId, bool isUrgent, int photoCount, DateTime createdAt);
        Task NotifyCaseResearchRequestedAsync(Guid caseId, Guid requestedBy);
        Task NotifyDonationVerifiedAsync(Guid? caseId, Guid donationId, decimal amount, decimal collectedAmount, Guid donorId);
        Task NotifyDonationRejectedAsync(Guid? caseId, Guid donationId, string? reason, Guid donorId);
        Task NotifyFundDonationCreatedAsync(Guid donationId, decimal amount, Guid donorId);
        Task NotifyDonationPendingCreatedAsync(Guid donationId, decimal amount, Guid? caseId, Guid donorId);
        Task NotifyDeliveryConfirmedAsync(Guid caseId, Guid itemId, int quantity, Guid donorId);
        Task NotifyNotificationCreatedAsync(Guid userId, Guid notificationId, string title, string message);
    }
}
