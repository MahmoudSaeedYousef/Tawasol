using System.Reflection;
using Moq;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Features.Donations.Queries.GetAdminDonations;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// صفحة تبرعات الحكيم: قائمة شاملة بفلترة وبحث وترقيم، ملخص على الكل،
// والحكيم بس اللي يوصلها.
public class AdminDonationsTests
{
    private static readonly Guid HakimId = Guid.NewGuid();

    private static Donation Financial(
        Guid donorId,
        decimal amount,
        DonationPurpose purpose,
        string referenceCode,
        DateTime createdAt,
        Guid? caseId = null,
        bool isAnonymous = false)
    {
        var donation = Donation.CreateFinancial(
            donorId, amount, proofPictureUrl: null,
            caseId: caseId,
            walletId: caseId is null ? Guid.NewGuid() : null,
            isAnonymous: isAnonymous,
            purpose: purpose,
            referenceCode: referenceCode);
        SetCreatedAt(donation, createdAt);
        return donation;
    }

    private static void SetCreatedAt(Donation donation, DateTime createdAt) =>
        typeof(Donation)
            .GetProperty(nameof(Donation.CreatedAt), BindingFlags.Public | BindingFlags.Instance)!
            .SetValue(donation, createdAt);

    private static GetAdminDonationsQueryHandler BuildHandler(
        List<Donation> donations,
        List<User>? users = null,
        Case? @case = null,
        string[]? roles = null)
    {
        var donationRepository = new Mock<IDonationRepository>();
        donationRepository
            .Setup(r => r.GetAllFinancialAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(donations);

        var userRepository = new Mock<IUserRepository>();
        userRepository
            .Setup(r => r.GetRolesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(roles ?? [CaseAccess.HakimRole]);
        userRepository
            .Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(users ?? []);

        var caseRepository = new Mock<ICaseRepository>();
        if (@case is not null)
        {
            caseRepository
                .Setup(r => r.GetByIdAsync(@case.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(@case);
        }

        return new GetAdminDonationsQueryHandler(
            donationRepository.Object, caseRepository.Object, userRepository.Object);
    }

    [Fact]
    public async Task The_list_is_newest_first_and_paged_with_the_filtered_total()
    {
        var donor = new User("أحمد المتبرع", "01000000001");
        var day = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var donations = new List<Donation>
        {
            Financial(donor.Id, 100m, DonationPurpose.Sadaqa, "AAAA22", day),
            Financial(donor.Id, 200m, DonationPurpose.Sadaqa, "BBBB33", day.AddDays(1)),
            Financial(donor.Id, 300m, DonationPurpose.Sadaqa, "CCCC44", day.AddDays(2))
        };

        var handler = BuildHandler(donations, [donor]);

        var firstPage = await handler.Handle(
            new GetAdminDonationsQuery(HakimId, Page: 1, PageSize: 2), CancellationToken.None);
        var secondPage = await handler.Handle(
            new GetAdminDonationsQuery(HakimId, Page: 2, PageSize: 2), CancellationToken.None);

        Assert.True(firstPage.IsSuccess);
        Assert.Equal(3, firstPage.Data!.TotalCount);
        Assert.Equal(new[] { 300m, 200m }, firstPage.Data.Items.Select(i => i.Amount));
        Assert.Equal(new[] { 100m }, secondPage.Data!.Items.Select(i => i.Amount));
        Assert.Equal(2, secondPage.Data.Page);
        Assert.All(firstPage.Data.Items, i => Assert.Equal("أحمد المتبرع", i.DonorName));
    }

    [Fact]
    public async Task Page_and_page_size_are_clamped_to_the_contract()
    {
        var handler = BuildHandler([]);

        var result = await handler.Handle(
            new GetAdminDonationsQuery(HakimId, Page: 0, PageSize: 500), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Data!.Page);
        Assert.Equal(100, result.Data.PageSize);
        Assert.Equal(0, result.Data.TotalCount);
    }

    [Fact]
    public async Task Status_purpose_and_general_only_filters_combine()
    {
        var donor = new User("سارة", "01000000002");
        var @case = new Case("حالة علاج", "وصف", null, 5000m, CaseItemType.Monetary, Guid.NewGuid());
        var day = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

        var generalZakatPending = Financial(
            donor.Id, 500m, DonationPurpose.ZakatMal, "DDDD55", day);
        var caseZakatPending = Financial(
            donor.Id, 700m, DonationPurpose.ZakatMal, "EEEE66", day.AddHours(1), caseId: @case.Id);
        var generalZakatVerified = Financial(
            donor.Id, 900m, DonationPurpose.ZakatMal, "FFFF77", day.AddHours(2));
        generalZakatVerified.Verify();
        var generalFeedingPending = Financial(
            donor.Id, 50m, DonationPurpose.Feeding, "GGGG88", day.AddHours(3));

        var handler = BuildHandler(
            [generalZakatPending, caseZakatPending, generalZakatVerified, generalFeedingPending],
            [donor], @case);

        var result = await handler.Handle(new GetAdminDonationsQuery(
            HakimId, Status: "Pending", Purpose: "ZakatMal", GeneralOnly: true),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var item = result.Data!.Items.Single();
        Assert.Equal(generalZakatPending.Id, item.Id);
        Assert.Null(item.CaseId);
        Assert.Null(item.CaseTitle);
        Assert.Equal(1, result.Data.TotalCount);
    }

    [Fact]
    public async Task A_case_donation_carries_its_case_title_and_reject_reason()
    {
        var donor = new User("خالد", "01000000003");
        var @case = new Case("عملية جراحية", "وصف", null, 5000m, CaseItemType.Monetary, Guid.NewGuid());
        var donation = Financial(
            donor.Id, 400m, DonationPurpose.Sadaqa, "HHHH99",
            new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), caseId: @case.Id);
        donation.StartConfirmationWindow();
        donation.Reject("التحويل مش واضح");

        var handler = BuildHandler([donation], [donor], @case);

        var result = await handler.Handle(
            new GetAdminDonationsQuery(HakimId, Status: "Rejected"), CancellationToken.None);

        var item = result.Data!.Items.Single();
        Assert.Equal(@case.Id, item.CaseId);
        Assert.Equal("عملية جراحية", item.CaseTitle);
        Assert.Equal("Rejected", item.Status);
        Assert.Equal("التحويل مش واضح", item.RejectReason);
        Assert.Equal(donation.ConfirmDeadline, item.ExpiresAt);
    }

    [Fact]
    public async Task Search_matches_the_reference_code_and_the_donor_name()
    {
        var donor = new User("منى عبد الرحمن", "01000000004");
        var other = new User("عمر", "01000000005");
        var day = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var byCode = Financial(donor.Id, 100m, DonationPurpose.Sadaqa, "KLMN23", day);
        var guest = Donation.CreateGuest(250m, caseId: null, "482936");
        SetCreatedAt(guest, day.AddHours(1));
        var unrelated = Financial(other.Id, 75m, DonationPurpose.Feeding, "PQRS45", day.AddHours(2));

        var handler = BuildHandler([byCode, guest, unrelated], [donor, other]);

        var codeSearch = await handler.Handle(
            new GetAdminDonationsQuery(HakimId, Search: "klmn"), CancellationToken.None);
        var nameSearch = await handler.Handle(
            new GetAdminDonationsQuery(HakimId, Search: "منى"), CancellationToken.None);
        var guestSearch = await handler.Handle(
            new GetAdminDonationsQuery(HakimId, Search: "4829"), CancellationToken.None);

        Assert.Equal(byCode.Id, codeSearch.Data!.Items.Single().Id);
        Assert.Equal(byCode.Id, nameSearch.Data!.Items.Single().Id);

        var guestItem = guestSearch.Data!.Items.Single();
        Assert.Equal(guest.Id, guestItem.Id);
        Assert.True(guestItem.IsGuest);
        Assert.Equal("تبرع ضيف", guestItem.DonorName);
    }

    [Fact]
    public async Task The_summary_covers_all_donations_not_the_current_filter()
    {
        var donor = new User("ليلى", "01000000006");
        var day = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

        var pendingZakat = Financial(donor.Id, 500m, DonationPurpose.ZakatMal, "TUVW67", day);
        var verifiedZakat = Financial(donor.Id, 1000m, DonationPurpose.ZakatMal, "XYZ289", day.AddHours(1));
        verifiedZakat.Verify();
        var pendingFeeding = Financial(donor.Id, 200m, DonationPurpose.Feeding, "ABCD34", day.AddHours(2));
        var rejectedSadaqa = Financial(donor.Id, 999m, DonationPurpose.Sadaqa, "EFGH56", day.AddHours(3));
        rejectedSadaqa.Reject("سبب الرفض");

        var handler = BuildHandler(
            [pendingZakat, verifiedZakat, pendingFeeding, rejectedSadaqa], [donor]);

        // الفلتر على الإطعام بس، والملخص لازم يفضل على الكل
        var result = await handler.Handle(
            new GetAdminDonationsQuery(HakimId, Purpose: "Feeding"), CancellationToken.None);

        Assert.Single(result.Data!.Items);
        var summary = result.Data.Summary;
        Assert.Equal(2, summary.PendingCount);
        Assert.Equal(700m, summary.PendingTotal);
        Assert.Equal(1000m, summary.VerifiedTotal);
        Assert.Equal(6, summary.ByPurpose.Count);

        var zakat = summary.ByPurpose.Single(p => p.Purpose == "ZakatMal");
        Assert.Equal(1, zakat.PendingCount);
        Assert.Equal(500m, zakat.PendingTotal);
        Assert.Equal(1, zakat.VerifiedCount);
        Assert.Equal(1000m, zakat.VerifiedTotal);

        var kaffara = summary.ByPurpose.Single(p => p.Purpose == "KaffaratYameen");
        Assert.Equal(0, kaffara.PendingCount);
        Assert.Equal(0m, kaffara.VerifiedTotal);
    }

    [Theory]
    [InlineData("Delivered", null)]
    [InlineData("Cancelled", null)]
    [InlineData("1", null)]
    [InlineData("مش حالة", null)]
    [InlineData(null, "General")]
    [InlineData(null, "SadaqaJariya")]
    [InlineData(null, "3")]
    public async Task An_unknown_status_or_purpose_is_refused(string? status, string? purpose)
    {
        var handler = BuildHandler([]);

        var result = await handler.Handle(
            new GetAdminDonationsQuery(HakimId, Status: status, Purpose: purpose),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.NotEmpty(result.Errors!);
    }

    [Fact]
    public async Task A_researcher_cannot_open_the_donations_page()
    {
        var handler = BuildHandler([], roles: [CaseAccess.ResearcherRole]);

        var result = await handler.Handle(
            new GetAdminDonationsQuery(Guid.NewGuid()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(CaseAccess.ForbiddenError, result.Errors!);
    }

    [Fact]
    public async Task A_user_without_roles_cannot_open_the_donations_page()
    {
        var handler = BuildHandler([], roles: []);

        var result = await handler.Handle(
            new GetAdminDonationsQuery(Guid.NewGuid()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(CaseAccess.ForbiddenError, result.Errors!);
    }
}
