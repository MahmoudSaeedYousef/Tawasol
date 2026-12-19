using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Users;

namespace Tawasol.Application.Interfaces.Services;

// أكواد أخطاء حذف الحساب الثابتة، عشان الـendpoint يحوّلها لأكواد HTTP
// واضحة والموبايل يفرّق بينها من غير ما يقرأ النص العربي.
public static class AccountDeletionErrors
{
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string PasswordRequired = "PASSWORD_REQUIRED";
    public const string InvalidPassword = "INVALID_PASSWORD";
    public const string AccountLocked = "ACCOUNT_LOCKED";
    public const string AccountSuspended = "ACCOUNT_SUSPENDED";
    public const string LastHakim = "ACCOUNT_DELETION_LAST_HAKIM";
    public const string NotRequested = "ACCOUNT_DELETION_NOT_REQUESTED";
    public const string AlreadyDue = "ACCOUNT_DELETION_ALREADY_DUE";
    public const string AlreadyDeleted = "ACCOUNT_ALREADY_DELETED";
}

// حالة وصول الحساب لوسيط الحماية في الـAPI: الطلب المجدول بيوقف
// الاستخدام العادي فوراً، والمحذوف نهائياً مالوش أي وصول.
public enum AccountAccessState
{
    Normal,
    DeletionPending,
    Deleted,

    // إيقاف الحكيم يسري فورًا على التوكنات السارية (قرار 18)
    Suspended
}

// نتيجة تشغيلة التنفيذ الدورية: حسابات اتنفذ حذفها، وصور بطاقات
// مرفوضة عدّت مدة الاحتفاظ واتمسحت مراجعها، وملفات دخلت طابور الحذف.
public record AccountDeletionRunResult(
    int AccountsDeleted,
    int RejectedIdentityImagesDeleted,
    int FilesQueued);

// حذف الحساب بطلب صاحبه: طلب موثّق بكلمة السر، إيقاف فوري، حذف نهائي
// بإخفاء الهوية بعد 30 يوم، وإلغاء ممكن أثناء المهلة بعد دخول موثّق.
public interface IAccountDeletionService
{
    // طلب الحذف: التحقق من كلمة السر فعلياً (مع قفل المحاولات)، وبعدها
    // إيقاف فوري وإبطال كل رموز التجديد ومسح توكن الإشعارات. الطلب
    // المتكرر أثناء المهلة بيرجع نفس الجدولة الأصلية.
    Task<Result<AccountDeletionStatusDto>> RequestAsync(
        Guid userId, string password, DateTime nowUtc, CancellationToken ct = default);

    // حالة الطلب القائم، أو فشل NotRequested لو مفيش طلب.
    Task<Result<AccountDeletionStatusDto>> GetAsync(
        Guid userId, CancellationToken ct = default);

    // إلغاء الطلب قبل ميعاد التنفيذ: الحساب يرجع شغال. بعد الميعاد
    // (حتى لو الجوب لسه ما نفذش) الإلغاء مرفوض، المهلة خلصت.
    Task<Result<AccountDeletionCancelledDto>> CancelAsync(
        Guid userId, DateTime nowUtc, CancellationToken ct = default);

    // حالة الوصول لوسيط الحماية: بتتقرأ مع كل طلب موثّق عشان الإيقاف
    // الفوري يسرى حتى على توكن دخول لسه ساري من قبل الطلب.
    Task<AccountAccessState> GetAccessStateAsync(
        Guid userId, CancellationToken ct = default);

    // التنفيذ الدوري: الحسابات اللي ميعادها جه بتتجهّل هويتها وسجلاتها
    // المالية بتفضل مجهولة، وصور البطاقات المرفوضة اللي عدّى 30 يوم
    // على رفضها بتتمسح. آمن يتنفذ أكتر من مرة.
    Task<AccountDeletionRunResult> ProcessDueAsync(
        DateTime nowUtc, CancellationToken ct = default);
}
