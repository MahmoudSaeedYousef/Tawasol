namespace Tawasol.Application.Common.Settings;

/// <summary>
/// إعدادات طلب الدفع المالي. القسم في appsettings: Donations
/// </summary>
public class DonationOptions
{
    public const string SectionName = "Donations";

    // أقل وأقصى مبلغ لتبرع الضيف: حماية من التبرعات الوهمية الصغيرة،
    // وسقف للمرة الواحدة. المسجل مش داخل في الحدود دي.
    public decimal GuestMinAmount { get; set; } = 10m;
    public decimal GuestMaxAmount { get; set; } = 50_000m;

    // أقصى عدد تبرعات ضيف من نفس الجهاز/العنوان في ٢٤ ساعة
    public int GuestDailyCap { get; set; } = 10;

    // إيصال التحويل إجباري من الأول في كل طلب دفع مالي (تصحيح
    // محمود 2026-12-19): مفيش طلب دفع من غير إيصال. العلم باقي
    // كمفتاح طوارئ بس وافتراضيه مفتوح.
    public bool RequireReceiptForCaseDonation { get; set; } = true;

}
