using Tawasol.Domain.Enums;
using Tawasol.Domain.ValueObjects;
using Xunit;

namespace Tawasol.Tests.Domain;

// الخزنة بتتحدد من الغرض مش من العميل:
// الزكاة لخزنة الزكاة دايماً، والصدقة على حالة لخزنة الحالات، وصدقة من غير حالة
// لخزنة الصدقة، والتشغيل لخزنة التشغيل.
public class WalletRoutingTests
{
    [Theory]
    [InlineData(DonationPurpose.ZakatMal)]
    [InlineData(DonationPurpose.ZakatFitr)]
    public void Zakat_always_goes_to_the_zakat_wallet_even_for_a_case(DonationPurpose purpose)
    {
        Assert.Equal(WalletCategory.ZakatFund, WalletRouting.For(purpose, hasCase: true));
        Assert.Equal(WalletCategory.ZakatFund, WalletRouting.For(purpose, hasCase: false));
    }

    [Fact]
    public void Sadaqa_on_a_case_goes_to_the_cases_wallet()
    {
        Assert.Equal(WalletCategory.CasesFund, WalletRouting.For(DonationPurpose.Sadaqa, hasCase: true));
    }

    [Fact]
    public void Sadaqa_without_a_case_goes_to_the_sadaqa_wallet()
    {
        Assert.Equal(WalletCategory.SadaqaFund, WalletRouting.For(DonationPurpose.Sadaqa, hasCase: false));
    }

    [Fact]
    public void Platform_operations_go_to_the_operations_wallet()
    {
        Assert.Equal(WalletCategory.OperationsFund, WalletRouting.For(DonationPurpose.PlatformOperations, hasCase: false));
    }

    [Fact]
    public void A_new_donation_defaults_to_sadaqa()
    {
        var donation = Tawasol.Domain.Entities.Donation.CreateFinancial(
            Guid.NewGuid(), 100m, proofPictureUrl: null, caseId: Guid.NewGuid());

        Assert.Equal(DonationPurpose.Sadaqa, donation.DonationPurpose);
        Assert.Equal(WalletCategory.CasesFund, donation.RequiredWallet());
    }
}
