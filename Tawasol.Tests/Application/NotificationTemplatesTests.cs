using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Features.Notifications;
using Tawasol.Application.Features.Notifications.Templates;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;
using Xunit;

namespace Tawasol.Tests.Application;

// قوالب الإشعارات المركزية: المحفوظ جوه التطبيق بالتفاصيل وبلغة
// صاحبه، وشاشة القفل صياغة عامة آمنة من غير مبالغ ولا أسباب رفض
// ولا أسماء حساسة، بأي لغة ولأي نوع — حتى النوع المش معروف.
public class NotificationTemplatesTests
{
    private static readonly string[] AllTypes =
    {
        PushNotificationData.DonationVerified,
        PushNotificationData.PledgeAccepted,
        PushNotificationData.PledgeRejected,
        PushNotificationData.PledgeCancelled,
        PushNotificationData.DeliveryConfirmed,
        PushNotificationData.CasePublished,
        PushNotificationData.CaseRejected,
        PushNotificationData.PledgeReminder,
        PushNotificationData.PledgeExpired,
        PushNotificationData.DonationReminder,
        PushNotificationData.DonationExpired,
        PushNotificationData.DonationRejected,
        PushNotificationData.IdentityApproved,
        PushNotificationData.IdentityRejected,
        PushNotificationData.ReviewQueueHakim,
        PushNotificationData.ReviewQueueResearcher,
    };

    [Theory]
    [InlineData(null, "ar")]
    [InlineData("", "ar")]
    [InlineData("ar", "ar")]
    [InlineData("ar-EG", "ar")]
    [InlineData("en", "en")]
    [InlineData("EN-us", "en")]
    [InlineData("fr", "ar")]
    public void Language_normalizes_to_arabic_or_english(string? input, string expected)
    {
        Assert.Equal(expected, UserLanguage.Normalize(input));
    }

    [Fact]
    public void User_language_defaults_to_arabic_and_normalizes_on_set()
    {
        var user = new User("مستخدم", "01000000000");
        Assert.Equal("ar", user.PreferredLanguage);

        user.SetPreferredLanguage("en-US");
        Assert.Equal("en", user.PreferredLanguage);

        user.SetPreferredLanguage("حاجة تانية");
        Assert.Equal("ar", user.PreferredLanguage);
    }

    [Fact]
    public void Saved_text_keeps_details_in_the_recipient_language()
    {
        var arabic = NotificationTemplates.DonationVerified("ar", 500, 50);
        Assert.Contains("500", arabic.Message);
        Assert.Contains("جنيه", arabic.Message);

        var english = NotificationTemplates.DonationVerified("en", 500, 50);
        Assert.Contains("500", english.Message);
        Assert.Contains("EGP", english.Message);
        Assert.DoesNotContain("جنيه", english.Message);

        var rejected = NotificationTemplates.CaseRejected(
            "ar", "حالة حساسة", "سبب سري");
        Assert.Contains("حالة حساسة", rejected.Message);
        Assert.Contains("سبب سري", rejected.Message);
    }

    [Fact]
    public void Delivery_title_is_arabic_for_arabic_users()
    {
        var arabic = NotificationTemplates.DeliveryConfirmed("ar", 3, "أرز", 30);
        Assert.DoesNotContain("Delivery Confirmed", arabic.Title);
        Assert.Contains("التسليم", arabic.Title);

        var english = NotificationTemplates.DeliveryConfirmed("en", 3, "rice", 30);
        Assert.Contains("Delivery confirmed", english.Title);
    }

    [Fact]
    public void Expired_pledge_text_does_not_blame_the_pledger()
    {
        // التعهد انتهى وهو مستني قبول الحكيم، فمفيش «لعدم التسليم».
        var arabic = NotificationTemplates.PledgeExpired("ar", "بطانية", 2);
        Assert.DoesNotContain("لعدم التسليم", arabic.Title + arabic.Message);
        Assert.Contains("مش تقصير منك", arabic.Message);
        Assert.Contains("بطانية", arabic.Message);

        var english = NotificationTemplates.PledgeExpired("en", "blanket", 2);
        Assert.Contains("isn't on you", english.Message);
    }

    [Fact]
    public void Phase_one_approval_texts_do_not_promise_submitting_a_case()
    {
        // المرحلة الأولى: الإضافة للباحث والحكيم بس، فإشعارا اعتماد
        // التسجيل وتأكيد الهوية ما يوعدوش المستخدم العادي بتقديم
        // حالة. لما العلم يتقلب ترجع الصياغة القديمة، والاختبار
        // بيتبع العلم في الحالتين.
        var registrationAr = NotificationTemplates.RegistrationApproved("ar");
        var registrationEn = NotificationTemplates.RegistrationApproved("en");
        var identityAr = NotificationTemplates.IdentityApproved("ar");
        var identityEn = NotificationTemplates.IdentityApproved("en");

        if (PhaseOneCaseCreationPolicy.StaffOnly)
        {
            Assert.Contains("تتعهد بتبرعات عينية وتتبرع من حسابك", registrationAr.Message);
            Assert.DoesNotContain("تقدم حالات", registrationAr.Message);
            Assert.Contains("pledge in-kind donations and donate from your account", registrationEn.Message);
            Assert.DoesNotContain("submit cases", registrationEn.Message);

            Assert.Contains("هويتك اتأكدت، شكراً ليك", identityAr.Message);
            Assert.Contains("بلّغ عن حالة", identityAr.Message);
            Assert.DoesNotContain("تبعت حالتك", identityAr.Message);
            Assert.Contains("Your identity is verified. Thank you.", identityEn.Message);
            Assert.Contains("Report a case", identityEn.Message);
            Assert.DoesNotContain("submit your case", identityEn.Message);
        }
        else
        {
            Assert.Contains("تقدم حالات", registrationAr.Message);
            Assert.Contains("submit cases", registrationEn.Message);
            Assert.Contains("تبعت حالتك", identityAr.Message);
            Assert.Contains("submit your case", identityEn.Message);
        }
    }

    [Fact]
    public void Lock_screen_is_generic_for_every_type_and_language()
    {
        foreach (var type in AllTypes)
        {
            foreach (var language in new[] { "ar", "en", null, "fr" })
            {
                var text = NotificationTemplates.LockScreen(type, language);
                Assert.False(string.IsNullOrWhiteSpace(text.Title));
                Assert.False(string.IsNullOrWhiteSpace(text.Message));
                // مفيش أرقام مبالغ ولا كلمات أسباب في الصياغة العامة.
                Assert.DoesNotContain("500", text.Title + text.Message);
                Assert.DoesNotContain("سبب الرفض", text.Title + text.Message);
                Assert.DoesNotContain("Reason:", text.Title + text.Message);
            }
        }
    }

    [Fact]
    public void Lock_screen_unknown_type_falls_back_to_generic_not_saved_text()
    {
        var arabic = NotificationTemplates.LockScreen("نوع_جديد", "ar");
        Assert.Equal("تحديث جديد في واصل", arabic.Title);

        var english = NotificationTemplates.LockScreen(null, "en");
        Assert.Equal("New update in Wasel", english.Title);
    }

    [Fact]
    public void Grouped_summary_shows_count_only()
    {
        var arabic = NotificationTemplates.GroupedSummary(4, "ar");
        Assert.Contains("4", arabic.Title);
        Assert.DoesNotContain("آخرها", arabic.Title + arabic.Message);

        var english = NotificationTemplates.GroupedSummary(4, "en");
        Assert.Equal("You have 4 new updates", english.Title);
    }

    [Fact]
    public void Review_queue_message_is_numeric_in_both_languages()
    {
        var categories = new[]
        {
            (NotificationTemplates.QueueFinancialDonations, 5),
            (NotificationTemplates.QueueIdentities, 2),
            (NotificationTemplates.QueueNewCases, 0),
        };

        var arabic = NotificationTemplates.ReviewQueueMessage(categories, "ar");
        Assert.Contains("5 تبرعات مالية بانتظار المراجعة", arabic);
        Assert.Contains("2 هويات بانتظار المراجعة", arabic);
        Assert.DoesNotContain("حالات جديدة", arabic);

        var english = NotificationTemplates.ReviewQueueMessage(categories, "en");
        Assert.Contains("5 financial donations awaiting review", english);
        Assert.Contains("2 identities awaiting review", english);

        Assert.Equal("طابور مراجعة الحكيم",
            NotificationTemplates.ReviewQueueTitle(true, "ar"));
        Assert.Equal("Hakim review queue",
            NotificationTemplates.ReviewQueueTitle(true, "en"));
    }

    [Fact]
    public async Task Smart_service_stores_lock_screen_text_not_saved_details()
    {
        // إشعار محفوظ فيه مبلغ وسبب واسم حالة، والمستلم إنجليزي وحرج
        // عشان يطلع فورًا بره الهدوء والسقف: اللي يوصل شاشة القفل
        // صياغة عامة إنجليزية، والمحفوظ زي ما هو بالتفاصيل.
        var saved = NotificationTemplates.CaseRejected(
            "en", "Sensitive case name", "secret rejection reason");
        var notification = new Notification(
            Guid.NewGuid(), saved.Title, saved.Message, Guid.NewGuid());

        var repo = new Mock<INotificationRepository>();
        repo.Setup(r => r.GetDecisionContextAsync(
                It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Notification>());
        repo.Setup(r => r.CountExternalPushSentAsync(
                It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var service = new SmartNotificationService(
            repo.Object, unitOfWork.Object,
            NullLogger<SmartNotificationService>.Instance);

        await service.NotifyAsync(notification, "device-token",
            new NotificationEventContext(
                PushNotificationData.CaseRejected,
                NotificationRecipientRelation.CaseOwner,
                NotificationPriority.Critical,
                Language: "en"));

        // مفيش إرسال فوري: نص القفل الآمن بيتحفظ على صف الـoutbox
        // والعامل الخلفي بيبعته بعد الحفظ.
        Assert.Equal("Update on your case", notification.PushTitle);
        Assert.DoesNotContain("Sensitive case name",
            notification.PushTitle + notification.PushBody);
        Assert.DoesNotContain("secret rejection reason",
            notification.PushTitle + notification.PushBody);
        // المحفوظ جوه التطبيق محتفظ بالتفاصيل زي ما هي.
        Assert.Contains("Sensitive case name", notification.Message);
        Assert.Contains("secret rejection reason", notification.Message);
    }
}
