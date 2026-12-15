namespace Tawasol.Domain.Enums;

// علاقة المستلم بالحدث: صاحب الشأن غير المتفرج، ونفس الشخص ممكن
// يوصله نفس الحدث بصفتين (صاحب حالة ومستخدم عادي مثلًا) فالمحرك
// بيخلي الأعلى أولوية بس هو اللي يوصل.
public enum NotificationRecipientRelation
{
    Guest = 0,
    Follower = 1,
    Hakim = 2,
    Researcher = 3,
    Pledger = 4,
    Donor = 5,
    CaseOwner = 6,

    // صاحب الحساب نفسه في حدث يخص حسابه (قرار هوية مثلًا).
    AccountOwner = 7
}
