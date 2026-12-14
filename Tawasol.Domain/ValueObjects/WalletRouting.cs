using Tawasol.Domain.Enums;

namespace Tawasol.Domain.ValueObjects;

// الخزنة بتتحدد من الغرض مش من العميل، والقاعدة هنا في الدومين عشان تتفرض في الكود
// مش في الواجهة بس:
// - الزكاة (مال أو فطر) في خزنة الزكاة دايماً، حتى لو التبرع مربوط بحالة.
// - الصدقة المربوطة بحالة في خزنة الحالات، والصدقة من غير حالة في خزنة الصدقة.
// - إطعام وكفارة يمين: صدقة برضه، فنفس قاعدة الصدقة بالظبط.
// - تشغيل المنصة في خزنة التشغيل.
public static class WalletRouting
{
    public static WalletCategory For(DonationPurpose purpose, bool hasCase) =>
        purpose switch
        {
            DonationPurpose.ZakatMal or DonationPurpose.ZakatFitr => WalletCategory.ZakatFund,
            DonationPurpose.PlatformOperations => WalletCategory.OperationsFund,
            DonationPurpose.Feeding
                or DonationPurpose.KaffaratYameen => hasCase ? WalletCategory.CasesFund : WalletCategory.SadaqaFund,
            _ => hasCase ? WalletCategory.CasesFund : WalletCategory.SadaqaFund
        };
}
