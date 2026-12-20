using Moq;
using Tawasol.Application.Features.Donations.Commands.CancelAcceptedPledge;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// إلغاء الحكيم لتعهد مقبول: بيحرر المحجوز، وبيشعر المتعهد بالسبب،
// والسبب إلزامي، والمعلّق مكانه الرفض مش الإلغاء ده.
public class CancelAcceptedPledgeTests
{
    private sealed record Fixture(
        CancelAcceptedPledgeCommandHandler Handler,
        Case Case,
        CaseItem Item,
        InKindDonation Pledge,
        User Donor,
        Mock<INotificationRepository> Notifications,
        Mock<ISmartNotificationService> Smart,
        Mock<ICaseUpdateService> Events);

    private static Fixture Build(int target = 5, int quantity = 5, bool verify = true)
    {
        var donor = new User("متعهد", "01000000009");
        var @case = new Case("حالة", "وصف", null, 0m, CaseItemType.PhysicalItem, Guid.NewGuid());
        var item = new CaseItem(@case.Id, "بطاطين", "وصف", CaseItemType.PhysicalItem, target);
        var pledge = new InKindDonation(donor.Id, item.Id, ItemCondition.New, quantity);
        if (verify)
        {
            pledge.Verify();
            item.Pledge(quantity); // القبول بيحجز الكمية في البند
        }

        var pledges = new Mock<IInKindDonationRepository>();
        pledges.Setup(r => r.GetByIdAsync(pledge.Id, It.IsAny<CancellationToken>())).ReturnsAsync(pledge);
        pledges.Setup(r => r.GetByIdForUpdateAsync(pledge.Id, It.IsAny<CancellationToken>())).ReturnsAsync(pledge);

        var items = new Mock<ICaseItemRepository>();
        items.Setup(r => r.GetByIdForUpdateAsync(item.Id, It.IsAny<CancellationToken>())).ReturnsAsync(item);

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(@case);

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(donor.Id, It.IsAny<CancellationToken>())).ReturnsAsync(donor);

        var notifications = new Mock<INotificationRepository>();
        var smart = new Mock<ISmartNotificationService>();
        var events = new Mock<ICaseUpdateService>();

        var handler = new CancelAcceptedPledgeCommandHandler(
            pledges.Object, items.Object, cases.Object, users.Object,
            notifications.Object, smart.Object, Mock.Of<IUnitOfWork>(), events.Object);

        return new Fixture(handler, @case, item, pledge, donor, notifications, smart, events);
    }

    [Fact]
    public async Task Cancelling_an_accepted_pledge_releases_the_reserved_quantity_and_notifies_the_donor()
    {
        var f = Build();
        Assert.Equal(CaseItemStatus.Pledged, f.Item.Status); // التغطية كاملة قبل الإلغاء

        var result = await f.Handler.Handle(
            new CancelAcceptedPledgeCommand(f.Pledge.Id, "المتعهد اعتذر"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(DonationStatus.Cancelled, f.Pledge.Status);
        Assert.Equal("المتعهد اعتذر", f.Pledge.RejectionReason);
        Assert.Equal("المتعهد اعتذر", f.Pledge.RejectionReasonForDonor);
        // الكمية رجعت مفتوحة لغيره فورًا والبند فتح تاني
        Assert.Equal(0, f.Item.PledgedAmount);
        Assert.Equal(0, f.Item.ReservedAmount);
        Assert.Equal(5, f.Item.RemainingAmount);
        Assert.Equal(CaseItemStatus.Available, f.Item.Status);

        // إشعار محفوظ للمتعهد، وخارجي عبر محرك الإشعارات الذكية
        f.Notifications.Verify(n => n.AddAsync(
            It.Is<Notification>(x => x.UserId == f.Donor.Id && x.Message.Contains("المتعهد اعتذر")),
            It.IsAny<CancellationToken>()), Times.Once);
        f.Smart.Verify(s => s.NotifyAsync(
            It.IsAny<Notification>(), It.IsAny<string?>(),
            It.Is<NotificationEventContext>(c => c.Type == PushNotificationData.PledgeCancelled),
            It.IsAny<CancellationToken>()), Times.Once);
        f.Events.Verify(e => e.NotifyPledgeCancelledAsync(
            f.Case.Id, f.Item.Id, f.Pledge.Id, f.Donor.Id, "بطاطين", 5, "المتعهد اعتذر"), Times.Once);
    }

    [Fact]
    public async Task Cancelling_a_partially_delivered_pledge_releases_only_the_undelivered_part()
    {
        var f = Build(target: 5, quantity: 5);
        // تسليم جزئي 2 من 5: الكمية على التعهد بتصغر، والمحجوز بيضم المسلّم
        f.Pledge.Quantity -= 2;
        f.Item.Fulfill(2);

        var result = await f.Handler.Handle(
            new CancelAcceptedPledgeCommand(f.Pledge.Id, "باقي الكمية مش هتوصل"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, f.Item.FulfilledAmount); // المسلّم ما اتلغاش
        Assert.Equal(2, f.Item.PledgedAmount);
        Assert.Equal(0, f.Item.ReservedAmount);
        Assert.Equal(3, f.Item.RemainingAmount); // المفتوح لغيره هو غير المسلّم بس
        Assert.Equal(CaseItemStatus.Available, f.Item.Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_reason_is_required(string? reason)
    {
        var f = Build();

        var result = await f.Handler.Handle(
            new CancelAcceptedPledgeCommand(f.Pledge.Id, reason), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("سبب إلغاء التعهد لازم يتكتب", result.Errors!.Single());
        Assert.Equal(DonationStatus.Verified, f.Pledge.Status);
        Assert.Equal(5, f.Item.ReservedAmount); // مفيش حاجة اتحررت
    }

    [Fact]
    public async Task A_pending_pledge_is_not_cancelled_here_it_goes_through_reject()
    {
        var f = Build(verify: false);

        var result = await f.Handler.Handle(
            new CancelAcceptedPledgeCommand(f.Pledge.Id, "سبب"), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("بالرفض", result.Errors!.Single());
        Assert.Equal(DonationStatus.Pending, f.Pledge.Status);
    }

    [Fact]
    public void The_cancel_accepted_route_is_hakim_only()
    {
        // مفيش مضيف اختبارات API في الريبو، فبنقفل الباب على مستوى
        // المصدر زي اختبار سياسات حد المعدل: المسار لازم يفضل مربوط
        // بدور الحكيم، فغير الحكيم بياخد 403 قبل ما يوصل للهاندلر.
        var endpoints = File.ReadAllText(Path.Combine(FindApiDirectory(), "Endpoints", "DonationEndpoints.cs"));
        var route = endpoints.Split('\n').Single(l => l.Contains("/pledges/{id:guid}/cancel-accepted"));

        Assert.Contains("[Authorize(Roles = \"Hakim\")]", route);
    }

    private static string FindApiDirectory()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                var candidate = Path.Combine(dir.FullName, "Tawasol.API");
                if (File.Exists(Path.Combine(candidate, "Program.cs")))
                    return candidate;
                dir = dir.Parent;
            }
        }

        throw new DirectoryNotFoundException("مش لاقي Tawasol.API/Program.cs فوق مكان تشغيل الاختبارات.");
    }
}
