using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;

namespace Tawasol.Domain.ValueObjects;

// فصل الخزاين مفروض في الكود مش في الواجهة:
// - فلوس الزكاة (خزنة الزكاة) ماينفعش تتصرف على تشغيل المنصة ولا مصاريفها.
// - فلوس التشغيل ماينفعش تتصرف كزكاة.
// أي صرف بيعلن غرضه، والقاعدة بتتفحص قبل أي خصم من الرصيد.
public static class WalletSpendingPolicy
{
    public static bool Allows(WalletCategory wallet, WalletSpendPurpose purpose) =>
        (wallet, purpose) switch
        {
            (WalletCategory.ZakatFund, WalletSpendPurpose.PlatformOperations) => false,
            (WalletCategory.OperationsFund, WalletSpendPurpose.Zakat) => false,
            _ => true
        };

    public static void EnsureAllows(WalletCategory wallet, WalletSpendPurpose purpose)
    {
        if (!Allows(wallet, purpose))
            throw new DomainException(
                $"فلوس خزنة {wallet} مينفعش تتصرف على {purpose}.");
    }
}
