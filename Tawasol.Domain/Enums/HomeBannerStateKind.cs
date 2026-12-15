namespace Tawasol.Domain.Enums;

// حالة حدث بانر الرئيسية على الحساب: اتشاف، أو اتقفل، أو اتأجل
// «فكرني بعدين»، أو اتشال من «اتشاف» عشان يرجع بعد التأجيل.
// Cleared شاهد قبر (tombstone): من غيره جهاز قديم ممكن يرفع
// «اتشاف» قديمة ويمسح قرار التأجيل اللي اتاخد على جهاز تاني.
public enum HomeBannerStateKind
{
    Seen = 1,
    Dismissed = 2,
    Snoozed = 3,
    Cleared = 4
}
