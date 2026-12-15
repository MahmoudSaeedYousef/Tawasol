namespace Tawasol.Domain.Enums;

// حالة مكان المتبرع في طابور دفع حالة قربت تكتمل:
// Waiting مستني دوره وكل الكنترول مقفولة عليه، Active هو الوحيد
// اللي يقدر يدفع وله ٣ دقائق، وباقي الحالات تاريخية: Completed
// تمّم الدفع، Left قفل/مشي، Expired وقته خلص أو اختفى، Released
// الطابور اتفك لأن الحالة رجعت مفتوحة أو اكتملت. الصف بيتحفظ بعد
// انتهاء الدور عشان جمهور إعادة الفتح بس.
public enum DonationQueueEntryStatus
{
    Waiting = 0,
    Active = 1,
    Completed = 2,
    Left = 3,
    Expired = 4,
    Released = 5
}
