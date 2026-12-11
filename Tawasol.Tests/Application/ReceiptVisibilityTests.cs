using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.DTOs.Donations;
using Xunit;

namespace Tawasol.Tests.Application;

// الإيصال بيظهر في شاشة مراجعة الحكيم وفي سجل المتبرع نفسه بس،
// ومش بيظهر في تفاصيل الحالة اللي أي متصفح بيشوفها.
public class ReceiptVisibilityTests
{
    [Fact]
    public void The_review_screen_carries_the_receipt()
    {
        Assert.NotNull(typeof(PendingDonationDto).GetProperty("ReceiptUrl"));
        Assert.NotNull(typeof(PendingDonationDto).GetProperty("ReceiptContentType"));
    }

    [Fact]
    public void The_donor_history_carries_the_receipt()
    {
        Assert.NotNull(typeof(DonationHistoryDto).GetProperty("ReceiptUrl"));
    }

    [Fact]
    public void The_case_donation_details_do_not_carry_the_receipt()
    {
        Assert.Null(typeof(DonationDto).GetProperty("ReceiptUrl"));
        Assert.Null(typeof(DonationDto).GetProperty("ReceiptContentType"));
    }
}
