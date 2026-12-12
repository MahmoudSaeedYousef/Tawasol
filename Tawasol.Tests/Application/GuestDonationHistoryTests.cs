using Moq;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Features.Donations.Queries.GetGuestDonations;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;
using Xunit;

namespace Tawasol.Tests.Application;

// «أثري» للزائر: تبرعات الجهاز ده بس، الأحدث الأول، والمؤكد لوحده هو اللي
// بيتحسب في الإجمالي؛ المعلّق والمرفوض ليهم أرقام لوحدهم.
public class GuestDonationHistoryTests
{
    private static readonly Guid CaseId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private static Donation Guest(decimal amount, string code, Guid? caseId = null)
    {
        var donation = Donation.CreateGuest(amount, caseId, code);
        return donation;
    }

    private static Mock<IDonationRepository> RepositoryReturning(params GuestDonationRow[] rows)
    {
        var repository = new Mock<IDonationRepository>();
        repository
            .Setup(r => r.GetGuestHistoryAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows.ToList());
        return repository;
    }

    [Fact]
    public async Task The_summary_counts_only_confirmed_money()
    {
        var verified = Guest(500m, "482936", CaseId);
        verified.Status = DonationStatus.Verified;

        var delivered = Guest(100m, "482937");
        delivered.Status = DonationStatus.Delivered;

        var pending = Guest(300m, "482938");

        var rejected = Guest(200m, "482939", CaseId);
        rejected.Reject("مبلغ غير مطابق");

        var handler = new GetGuestDonationsQueryHandler(RepositoryReturning(
            new GuestDonationRow(verified, "عملية قلب"),
            new GuestDonationRow(delivered, null),
            new GuestDonationRow(pending, null),
            new GuestDonationRow(rejected, "عملية قلب")).Object);

        var result = await handler.Handle(
            new GetGuestDonationsQuery("device-hash", "ip-hash"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var data = result.Data!;

        Assert.Equal(600m, data.TotalAmount);   // 500 + 100
        Assert.Equal(300m, data.PendingAmount);
        Assert.Equal(4, data.Count);
        Assert.Equal(1, data.PendingCount);
        Assert.Equal(2, data.VerifiedCount);    // Verified + Delivered
        Assert.Equal(1, data.RejectedCount);

        // سبب الرفض بيوصل للمستخدم، والتبرع العام مالوش اسم حالة
        var rejectedItem = data.Donations.Single(d => d.Status == nameof(DonationStatus.Rejected));
        Assert.Equal("مبلغ غير مطابق", rejectedItem.RejectionReason);

        var general = data.Donations.Single(d => d.Status == nameof(DonationStatus.Delivered));
        Assert.Null(general.CaseTitle);
        Assert.Null(general.CaseId);
    }

    [Fact]
    public async Task The_history_is_newest_first()
    {
        var older = Guest(100m, "482936");
        var newer = Guest(200m, "482937");

        var handler = new GetGuestDonationsQueryHandler(RepositoryReturning(
            new GuestDonationRow(older, null),
            new GuestDonationRow(newer, null)).Object);

        var result = await handler.Handle(new GetGuestDonationsQuery("d", null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(newer.Id, result.Data!.Donations[0].Id);
    }

    [Fact]
    public async Task A_device_with_no_donations_gets_an_empty_list_and_no_error()
    {
        var handler = new GetGuestDonationsQueryHandler(RepositoryReturning().Object);

        var result = await handler.Handle(new GetGuestDonationsQuery("d", "f"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Data!.Donations);
        Assert.Equal(0, result.Data!.Count);
        Assert.Equal(0m, result.Data!.TotalAmount);
    }

    [Fact]
    public async Task Without_a_device_id_the_query_is_refused()
    {
        var handler = new GetGuestDonationsQueryHandler(RepositoryReturning().Object);

        var result = await handler.Handle(new GetGuestDonationsQuery(null, null), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(GetGuestDonationsQueryHandler.DeviceRequired, result.Errors!);
    }

    [Fact]
    public async Task The_page_is_capped_even_if_a_bigger_size_is_requested()
    {
        var repository = RepositoryReturning();
        var handler = new GetGuestDonationsQueryHandler(repository.Object);

        await handler.Handle(new GetGuestDonationsQuery("d", null, Take: 500), CancellationToken.None);

        repository.Verify(r => r.GetGuestHistoryAsync(
            "d", null, GetGuestDonationsQueryHandler.MaxItems, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void The_device_hash_is_stable_and_different_from_the_ip_hash()
    {
        var device = GuestFingerprint.ComputeDevice("device-1");

        Assert.Equal(device, GuestFingerprint.ComputeDevice(" device-1 "));
        Assert.NotEqual(device, GuestFingerprint.Compute("10.0.0.1", "device-1"));
        Assert.Null(GuestFingerprint.ComputeDevice(null));
        Assert.Null(GuestFingerprint.ComputeDevice("   "));
    }
}
