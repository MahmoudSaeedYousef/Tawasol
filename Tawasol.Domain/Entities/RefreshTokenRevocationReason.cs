namespace Tawasol.Domain.Entities;

// سبب إبطال رمز التجديد. التدوير العادي سببه Rotated (مش اشتباه)،
// وأي سبب تاني معناه إن الجلسة اتقفلت بقرار (خروج/تعليق/كلمة سر...).
// القيم بتبدأ من 1 عشان القيمة الافتراضية (0) تفضل «مفيش سبب مسجل»
// للصفوف القديمة اللي اتقفلت قبل ما العمود ده يتضاف.
public enum RefreshTokenRevocationReason
{
    Rotated = 1,
    Logout = 2,
    ReuseDetected = 3,
    Suspended = 4,
    AccountDeletion = 5,
    PasswordChanged = 6,
    RoleChanged = 7,
    AbsoluteExpiry = 8,
    AdminRevoked = 9,
    Cleanup = 10
}
