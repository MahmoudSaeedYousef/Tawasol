namespace Tawasol.Application.Common.Settings;

/// <summary>
/// إعدادات فحص موقع الباحث عند تأكيد التسليم.
/// القسم في appsettings: Delivery:LocationVerification
/// </summary>
public class LocationVerificationOptions
{
    public const string SectionName = "Delivery:LocationVerification";

    // تشغيل/تعطيل فحص المسافة بالكامل. الافتراضي: true
    public bool Enabled { get; set; } = true;

    // أقصى مسافة مسموحة بالمتر بين موقع الباحث وموقع الحالة. الافتراضي: 500
    public double MaxDistanceMeters { get; set; } = 500;
}
