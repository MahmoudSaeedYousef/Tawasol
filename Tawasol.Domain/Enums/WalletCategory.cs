namespace Tawasol.Domain.Enums;

// أرقام صريحة لأنها محفوظة في الداتابيز: ممنوع تغيير قيمة موجودة
public enum WalletCategory
{
    GeneralFund = 0,
    CasesFund = 1,
    EmergencyFund = 2,

    // زكاة (مال أو فطر): حساب لوحده، ومينفعش يتصرف على تشغيل المنصة
    ZakatFund = 3,

    // صدقة من غير حالة
    SadaqaFund = 4,

    // تشغيل المنصة ومصاريفها
    OperationsFund = 5
}
