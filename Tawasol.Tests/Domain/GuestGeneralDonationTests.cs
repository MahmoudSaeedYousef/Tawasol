using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.ValueObjects;
using Xunit;

namespace Tawasol.Tests.Domain;

// التبرع العام: تبرع ضيف من غير حالة خالص (للصندوق العام).
// نفس قواعد تبرع الحالة: كود مرجعي، إيصال اختياري، ومراجعة الحكيم قبل الاعتماد.
public class GuestGeneralDonationTests
{
    private static readonly Guid CaseId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    [Fact]
    public void A_general_guest_donation_has_no_case_and_no_account()
    {
        var donation = Donation.CreateGuest(500m, caseId: null, "482936");

        Assert.Null(donation.CaseId);
        Assert.Null(donation.DonorId);
        Assert.True(donation.IsGuestDonation);
        Assert.Equal("482936", donation.ReferenceCode);
        Assert.Equal(DonationType.Financial, donation.Type);
        Assert.Equal(DonationStatus.Pending, donation.Status);
        Assert.Equal(500m, donation.Amount);
    }

    [Fact]
    public void A_general_guest_donation_goes_to_the_sadaqa_wallet()
    {
        var general = Donation.CreateGuest(500m, caseId: null, "482936");
        var onCase = Donation.CreateGuest(500m, CaseId, "482937");

        // من غير حالة: خزنة الصدقة. على حالة: خزنة الحالات.
        Assert.Equal(WalletCategory.SadaqaFund, general.RequiredWallet());
        Assert.Equal(WalletCategory.CasesFund, onCase.RequiredWallet());
    }

    [Fact]
    public void A_general_guest_donation_can_carry_a_receipt()
    {
        var donation = Donation.CreateGuest(500m, caseId: null, "482936");

        donation.SetGuestReceipt("/uploads/receipts/g.pdf", "application/pdf", DateTime.UtcNow);

        Assert.Equal("/uploads/receipts/g.pdf", donation.ReceiptUrl);
        Assert.Equal("application/pdf", donation.ReceiptContentType);
    }

    [Fact]
    public void A_general_guest_donation_still_needs_a_reference_code()
    {
        Assert.Throws<DomainException>(() => Donation.CreateGuest(500m, caseId: null, "12"));
    }

    [Fact]
    public void A_general_guest_donation_without_an_amount_is_refused()
    {
        Assert.Throws<DomainException>(() => Donation.CreateGuest(0m, caseId: null, "482936"));
    }

    [Fact]
    public void A_general_donation_is_not_inside_any_case_and_changes_no_case_number()
    {
        var @case = new Case("عملية قلب", "وصف", null, 10_000m, CaseItemType.Monetary, Guid.NewGuid());
        @case.Donations.Add(Donation.CreateFinancial(Guid.NewGuid(), 2_500m, null, @case.Id));

        var general = Donation.CreateGuest(1_500m, caseId: null, "482936");

        // التبرع العام مش مربوط بحالة، فمش بيدخل في مجموع تبرعاتها
        Assert.DoesNotContain(general, @case.Donations);
        Assert.Equal(2_500m, @case.PledgedAmountFromDonations);
        Assert.Equal(1, @case.DonorsCount);
    }
}
