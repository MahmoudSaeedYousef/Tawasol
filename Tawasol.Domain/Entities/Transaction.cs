using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;

namespace Tawasol.Domain.Entities;

public class Transaction
{
    public Guid Id { get; private set; }
    public Guid WalletId { get; private set; } // المحفظة اللي اتأثرت بالزيادة أو النقصان
    public decimal Amount { get; private set; }
    public TransactionType Type { get; private set; } // Credit (إيداع) أو Debit (سحب)
    public string Description { get; private set; } // وصف الحركة (مثلاً: إيداع تبرع مالي، أو صرف لمستفيد)
    public DateTime CreatedAt { get; private set; }

    // العلاقات (الـ Navigation Property للـ Wallet لو محتاجها)
    public Wallet Wallet { get; private set; }

    // الـ Private Constructor الخاص بالـ EF Core
    private Transaction() { }

    // الـ Public Constructor لبناء الحركة المحاسبية الصارمة
    public Transaction(Guid walletId, decimal amount, TransactionType type, string description)
    {
        if (amount <= 0)
            throw new DomainException("Transaction amount must be positive.");
        
        if (string.IsNullOrWhiteSpace(description))
            throw new DomainException("Transaction description is required.");

        Id = Guid.NewGuid();
        WalletId = walletId;
        Amount = amount;
        Type = type;
        Description = description;
        CreatedAt = DateTime.UtcNow; // تسجيل لحظة دخول أو خروج الفلوس بالملي
    }
}