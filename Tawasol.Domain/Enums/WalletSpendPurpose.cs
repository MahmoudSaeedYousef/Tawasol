namespace Tawasol.Domain.Enums;

// الغرض اللي الفلوس بتتصرف فيه من الخزنة. السحب بيطلبه بالاسم ده إجباري
// عشان أي كود صرف جديد يعلن غرضه، ومينفعش يصرف بالغلط.
public enum WalletSpendPurpose
{
    // صرف على أهل الزكاة
    Zakat = 1,

    // صرف على حالة إنسانية
    Case = 2,

    // صرف على صدقة
    Sadaqa = 3,

    // مصاريف وتشغيل المنصة
    PlatformOperations = 4,

    // طوارئ
    Emergency = 5
}
