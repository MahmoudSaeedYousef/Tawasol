namespace Tawasol.Application.Common.Settings;

/// <summary>
/// إعدادات التعهد المالي. القسم في appsettings: Donations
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

    // إيصال التحويل إلزامي مع تعهد الحالة. مقفول افتراضياً عشان النسخ القديمة
    // من الموبايل (اللي مش بتبعت إيصال مع التعهد) ماتتكسرش، وبيتفتح لما
    // الموبايل الجديد ينزل.
    public bool RequireReceiptForCaseDonation { get; set; } = false;

    // حجز مبلغ التبرع المؤقت قبل التحويل بره السيستم: مهلة قصيرة
    // (٥ دقائق) وتمديدين كحد أقصى بالـheartbeat، يعني أقصى عمر
    // للحجز ١٥ دقيقة وبعدها المبلغ يرجع متاح لغيره تلقائياً.
    public int HoldMinutes { get; set; } = 5;
    public int HoldMaxExtensions { get; set; } = 2;
}
