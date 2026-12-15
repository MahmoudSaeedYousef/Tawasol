using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Xunit;

namespace Tawasol.Tests.Application;

// عقد بيانات التنقل مع الموبايل: الضغط على الـpush يودّي للحالة، ما عدا
// رفض الحالة والإشعار اللي من غير حالة بيودّوا لقائمة الإشعارات.
public class PushNotificationDataTests
{
    [Fact]
    public void Case_event_targets_the_case_with_ids()
    {
        var caseId = Guid.NewGuid();
        var notification = new Notification(Guid.NewGuid(), "عنوان", "نص", caseId);

        var data = PushNotificationData.For(notification, PushNotificationData.DonationVerified);

        Assert.Equal("donation_verified", data["type"]);
        Assert.Equal("case", data["target"]);
        Assert.Equal(caseId.ToString(), data["caseId"]);
        Assert.Equal(notification.Id.ToString(), data["notificationId"]);
    }

    [Fact]
    public void Rejected_case_targets_the_notifications_list()
    {
        var notification = new Notification(Guid.NewGuid(), "عنوان", "نص", Guid.NewGuid());

        var data = PushNotificationData.For(notification, PushNotificationData.CaseRejected);

        Assert.Equal("notifications", data["target"]);
        // الـcaseId لسه بيتبعت: الموبايل يقدر يستخدمه لو احتاجه، بس الهدف
        // المعلن هو القائمة لأن الحالة المرفوضة ممكن ما تتفتحش.
        Assert.True(data.ContainsKey("caseId"));
    }

    [Fact]
    public void Notification_without_a_case_targets_the_notifications_list()
    {
        var notification = new Notification(Guid.NewGuid(), "عنوان", "نص");

        var data = PushNotificationData.For(notification, PushNotificationData.DonationVerified);

        Assert.Equal("notifications", data["target"]);
        Assert.False(data.ContainsKey("caseId"));
        Assert.Equal(notification.Id.ToString(), data["notificationId"]);
    }
}
