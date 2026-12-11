using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Xunit;

namespace Tawasol.Tests.Domain;

// قواعد حالة التبرع: الحماية المنطقية اللي بتشتغل بعد قفل الصف في اعتماد التبرع.
public class DonationTests
{
    private static Donation PendingFinancial() =>
        Donation.CreateFinancial(Guid.NewGuid(), 100m, proofPictureUrl: null, caseId: Guid.NewGuid());

    [Fact]
    public void Verify_marks_a_pending_donation_as_verified()
    {
        var donation = PendingFinancial();

        donation.Verify();

        Assert.Equal(DonationStatus.Verified, donation.Status);
    }

    // الاعتماد التاني لنفس التبرع بيترفض هنا: ده الضمانة اللي بتشتغل بعد ما القفل
    // بيخلي الاعتماد التاني يستنى الأول ويقرا الحالة الجديدة.
    [Fact]
    public void Verify_rejects_a_donation_that_is_already_verified()
    {
        var donation = PendingFinancial();
        donation.Verify();

        Assert.Throws<DomainException>(() => donation.Verify());
    }

    [Fact]
    public void MarkAsDelivered_requires_a_verified_donation()
    {
        var donation = PendingFinancial();

        Assert.Throws<DomainException>(() => donation.MarkAsDelivered());
    }
}
