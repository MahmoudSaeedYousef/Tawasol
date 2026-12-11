using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Xunit;

namespace Tawasol.Tests.Domain;

// فصل الخزاين: فلوس الزكاة ماينفعش تتصرف على تشغيل المنصة ولا مصاريفها،
// وفلوس التشغيل ماينفعش تتصرف كزكاة. القاعدة في الكود مش في الواجهة.
public class WalletSpendingPolicyTests
{
    private static Wallet Funded(WalletCategory category, decimal balance)
    {
        var wallet = new Wallet(category);
        wallet.Deposit(balance);
        return wallet;
    }

    [Fact]
    public void Zakat_money_cannot_be_spent_on_platform_operations()
    {
        var wallet = Funded(WalletCategory.ZakatFund, 1000m);

        Assert.Throws<DomainException>(() => wallet.Withdraw(100m, WalletSpendPurpose.PlatformOperations));
        Assert.Equal(1000m, wallet.Balance);
    }

    [Fact]
    public void Operations_money_cannot_be_spent_as_zakat()
    {
        var wallet = Funded(WalletCategory.OperationsFund, 1000m);

        Assert.Throws<DomainException>(() => wallet.Withdraw(100m, WalletSpendPurpose.Zakat));
        Assert.Equal(1000m, wallet.Balance);
    }

    [Fact]
    public void Zakat_money_can_be_spent_on_a_case()
    {
        var wallet = Funded(WalletCategory.ZakatFund, 1000m);

        wallet.Withdraw(400m, WalletSpendPurpose.Case);

        Assert.Equal(600m, wallet.Balance);
    }

    [Fact]
    public void Operations_money_can_be_spent_on_operations()
    {
        var wallet = Funded(WalletCategory.OperationsFund, 500m);

        wallet.Withdraw(200m, WalletSpendPurpose.PlatformOperations);

        Assert.Equal(300m, wallet.Balance);
    }

    [Fact]
    public void Spending_more_than_the_balance_is_still_refused()
    {
        var wallet = Funded(WalletCategory.SadaqaFund, 100m);

        Assert.Throws<DomainException>(() => wallet.Withdraw(150m, WalletSpendPurpose.Sadaqa));
    }
}
