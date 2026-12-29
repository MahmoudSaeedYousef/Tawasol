using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Xunit;

namespace Tawasol.Tests.Application;

// عقد بيانات التنقل مع الموبايل: الضغط على الـpush يودّي لمكان
// الإجراء المطلوب — تبرع/تعهد صاحب الإشعار يودّي «أثري» على
// الطلب نفسه، نشر الحالة يودّي الحالة، ورفض الحالة للقائمة.
public class PushNotificationDataTests
{
    [Fact]
    public void Donation_event_targets_athry_with_the_donation_id()
    {
        var caseId = Guid.NewGuid();
        var donationId = Guid.NewGuid();
        var notification = new Notification(Guid.NewGuid(), "عنوان", "نص", caseId);
        notification.SetIdentity(
            PushNotificationData.DonationSuspended,
            $"donation_suspended:{donationId}:{DateTime.UtcNow:O}");

        var data = PushNotificationData.For(
            notification, PushNotificationData.DonationSuspended);

        Assert.Equal("donation_suspended", data["type"]);
        // مكان الإجراء (رفع المرفق الناقص) هو «أثري» على الطلب
        // المعلّق نفسه، مش صفحة الحالة.
        Assert.Equal("athry", data["target"]);
        Assert.Equal(donationId.ToString(), data["donationId"]);
        Assert.Equal(caseId.ToString(), data["caseId"]);
        Assert.Equal(notification.Id.ToString(), data["notificationId"]);
    }

    [Fact]
    public void Pledge_event_targets_athry_with_the_pledge_id()
    {
        var pledgeId = Guid.NewGuid();
        var notification = new Notification(
            Guid.NewGuid(), "عنوان", "نص", Guid.NewGuid());
        notification.SetIdentity(
            PushNotificationData.PledgeProofReminder,
            $"pledge_proof_reminder:{pledgeId}");

        var data = PushNotificationData.For(
            notification, PushNotificationData.PledgeProofReminder);

        Assert.Equal("athry", data["target"]);
        Assert.Equal(pledgeId.ToString(), data["pledgeId"]);
        Assert.False(data.ContainsKey("donationId"));
    }

    [Fact]
    public void Case_published_targets_the_case()
    {
        var caseId = Guid.NewGuid();
        var notification = new Notification(Guid.NewGuid(), "عنوان", "نص", caseId);

        var data = PushNotificationData.For(
            notification, PushNotificationData.CasePublished);

        Assert.Equal("case", data["target"]);
        Assert.Equal(caseId.ToString(), data["caseId"]);
    }

    [Theory]
    [InlineData(PushNotificationData.ReviewQueueHakim, "review")]
    [InlineData(PushNotificationData.ReviewQueueResearcher, "researcher")]
    [InlineData(PushNotificationData.IdentityRejected, "account")]
    [InlineData(PushNotificationData.RegistrationApproved, "notifications")]
    public void Target_follows_the_action_place(string type, string target)
    {
        Assert.Equal(target, PushNotificationData.TargetFor(type, Guid.NewGuid()));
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
    public void General_donation_without_a_case_still_targets_athry()
    {
        var notification = new Notification(Guid.NewGuid(), "عنوان", "نص");

        var data = PushNotificationData.For(notification, PushNotificationData.DonationVerified);

        // تبرع عام من غير حالة: «أثري» هي مكان طلبه برضه.
        Assert.Equal("athry", data["target"]);
        Assert.False(data.ContainsKey("caseId"));
        Assert.Equal(notification.Id.ToString(), data["notificationId"]);
    }
}
