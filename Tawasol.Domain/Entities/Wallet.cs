using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Domain.Entities;

public class Wallet
{
    public Guid Id { get; private set; }
    public WalletCategory Category { get; private set; }
    public decimal Balance { get; private set; }

    private Wallet() { }

    public Wallet(WalletCategory category)
    {
        Id = Guid.NewGuid();
        Category = category;
        Balance = 0;
    }

    public void Deposit(decimal amount)
    {
        if (amount <= 0) throw new DomainException("Deposit amount must be positive.");
        Balance += amount;
    }

    // السحب بيطلب غرضه إجباري، والقاعدة بتتفحص قبل أي خصم:
    // زكاة ماينفعش تتصرف على تشغيل، وتشغيل ماينفعش يتصرف كزكاة.
    public void Withdraw(decimal amount, WalletSpendPurpose purpose)
    {
        if (amount <= 0) throw new DomainException("Withdrawal amount must be positive.");

        WalletSpendingPolicy.EnsureAllows(Category, purpose);

        if (amount > Balance) throw new DomainException("Insufficient balance.");
        Balance -= amount;
    }
}
