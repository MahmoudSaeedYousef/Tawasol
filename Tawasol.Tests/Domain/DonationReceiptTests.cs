using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Xunit;

namespace Tawasol.Tests.Domain;

// إيصال التبرع: اختياري، لصاحبه بس، وممكن يتستبدل قبل المراجعة
public class DonationReceiptTests
{
    private static readonly Guid DonorId = Guid.NewGuid();

    private static Donation FinancialDonation() =>
        Donation.CreateFinancial(DonorId, 500m, proofPictureUrl: null, caseId: Guid.NewGuid());

    [Fact]
    public void A_pending_donation_takes_a_receipt_from_its_owner()
    {
        var donation = FinancialDonation();
        var uploadedAt = DateTime.UtcNow;

        donation.SetReceipt(DonorId, "receipts/a.pdf", "application/pdf", uploadedAt);

        Assert.Equal("receipts/a.pdf", donation.ReceiptUrl);
        Assert.Equal("application/pdf", donation.ReceiptContentType);
        Assert.Equal(uploadedAt, donation.ReceiptUploadedAt);
    }

    [Fact]
    public void Someone_else_cannot_attach_a_receipt()
    {
        var donation = FinancialDonation();

        Assert.Throws<DomainException>(() =>
            donation.SetReceipt(Guid.NewGuid(), "receipts/a.pdf", "application/pdf", DateTime.UtcNow));
        Assert.Null(donation.ReceiptUrl);
    }

    [Fact]
    public void A_receipt_can_be_replaced_before_review()
    {
        var donation = FinancialDonation();
        donation.SetReceipt(DonorId, "receipts/a.pdf", "application/pdf", DateTime.UtcNow);
        var replacedAt = DateTime.UtcNow.AddMinutes(5);

        donation.SetReceipt(DonorId, "receipts/b.jpg", "image/jpeg", replacedAt);

        Assert.Equal("receipts/b.jpg", donation.ReceiptUrl);
        Assert.Equal("image/jpeg", donation.ReceiptContentType);
        Assert.Equal(replacedAt, donation.ReceiptUploadedAt);
    }

    [Fact]
    public void A_reviewed_donation_cannot_change_its_receipt()
    {
        var donation = FinancialDonation();
        donation.Verify();

        Assert.False(donation.CanChangeReceipt);
        Assert.Throws<DomainException>(() =>
            donation.SetReceipt(DonorId, "receipts/a.pdf", "application/pdf", DateTime.UtcNow));
    }

    [Fact]
    public void A_receipt_without_a_file_is_refused()
    {
        var donation = FinancialDonation();

        Assert.Throws<DomainException>(() =>
            donation.SetReceipt(DonorId, "   ", "application/pdf", DateTime.UtcNow));
    }

    [Fact]
    public void The_guard_passes_for_the_owner_of_a_pending_donation()
    {
        var donation = FinancialDonation();

        Assert.True(donation.CanChangeReceipt);
        donation.EnsureCanSetReceipt(DonorId);
    }

    [Fact]
    public void An_in_kind_donation_does_not_take_a_receipt()
    {
        var inKind = Donation.CreateInKind(DonorId, Guid.NewGuid());

        Assert.Throws<DomainException>(() =>
            inKind.SetReceipt(DonorId, "receipts/a.pdf", "application/pdf", DateTime.UtcNow));
    }
}
