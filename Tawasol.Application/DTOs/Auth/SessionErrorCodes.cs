namespace Tawasol.Application.DTOs.Auth;

// أكواد ثابتة في جسم رد التجديد الفاشل (401) عشان العميل يفرّق بين
// «الجلسة انتهت» و«الجلسة اتلغت» و«إعادة استخدام» و«الحساب موقوف»
// من غير تخمين من نص الرسالة. الحقل code في Result اختياري، فباقي
// ردود الـAPI ما بتتغيرش.
public static class SessionErrorCodes
{
    public const string SessionExpired = "SESSION_EXPIRED";
    public const string SessionInvalid = "SESSION_INVALID";
    public const string SessionRevoked = "SESSION_REVOKED";
    public const string SessionReuseDetected = "SESSION_REUSE_DETECTED";
    public const string AccountSuspended = "ACCOUNT_SUSPENDED";
    public const string AccountDeletionPending = "ACCOUNT_DELETION_PENDING";
}
