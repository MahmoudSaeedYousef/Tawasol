namespace Tawasol.Domain.Enums;

// حالة طلب استرداد كلمة السر (قرار محمود 2026-12-19): الطلب بيروح
// للحكيم، وموافقته بتولّد رابط تعيين كلمة سر جديدة بمهلة 30 دقيقة.
public enum PasswordResetRequestStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Used = 3
}
