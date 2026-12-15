using Tawasol.Domain.Enums;

namespace Tawasol.Application.Common.Donations;

// تحويل غرض التبرع اللي جاي من العميل: الفاضي صدقة (توافق خلفي)،
// والمعروف زي ما هو، وغير المعروف مرفوض بدل ما يتحول صدقة بصمت
// ويتوجّه لخزنة غلط (زكاة/كفارة تتسجل صدقة).
public static class DonationPurposeParser
{
    public const string InvalidPurpose = "INVALID_DONATION_PURPOSE";
    public const string InvalidPurposeMessage = "غرض التبرع مش معروف. اختار الغرض من القائمة وحاول تاني.";

    public static bool TryParse(string? raw, out DonationPurpose purpose)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            purpose = DonationPurpose.Sadaqa;
            return true;
        }

        return Enum.TryParse(raw.Trim(), true, out purpose) && Enum.IsDefined(purpose);
    }
}
