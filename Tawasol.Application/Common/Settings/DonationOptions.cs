namespace Tawasol.Application.Common.Settings;

/// <summary>
/// إعدادات التعهد المالي. القسم في appsettings: Donations
/// </summary>
public class DonationOptions
{
    public const string SectionName = "Donations";

    // إيصال التحويل إلزامي مع تعهد الحالة. مقفول افتراضياً عشان النسخ القديمة
    // من الموبايل (اللي مش بتبعت إيصال مع التعهد) ماتتكسرش، وبيتفتح لما
    // الموبايل الجديد ينزل.
    public bool RequireReceiptForCaseDonation { get; set; } = false;
}
