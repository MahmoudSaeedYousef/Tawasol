namespace Tawasol.Domain.Enums;

// غرض التبرع المالي. مفيش مقدار لكل فرد ومفيش أي حساب تلقائي — وسم بس.
public enum DonationPurpose
{
    // زكاة مال
    ZakatMal = 1,

    // زكاة فطر
    ZakatFitr = 2,

    // صدقة (الافتراضي)
    Sadaqa = 3,

    // تشغيل المنصة
    PlatformOperations = 4,

    // إطعام
    Feeding = 5,

    // كفارة يمين
    KaffaratYameen = 6
}
