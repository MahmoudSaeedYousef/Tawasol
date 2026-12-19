namespace Tawasol.Application.DTOs.Auth;

public record AuthResponseDto(
    string Id,             // 👈 ضيف ده ضروري
    string Token,
    string RefreshToken,
    string FullName,
    string PhoneNumber,
    string Role,
    int Points,
    string RankTitle,    // 👈 ضيف ده عشان يظهر "جار الخير" أو غيره
    // نفس الاسم اللي التطبيق بيقراه، وبيرجع مع الدخول والتحديث عشان
    // المدخل يظهر من أول لحظة من غير ما يستنى نداء البروفايل
    bool CanViewLogs,
    // إضافة لا تكسر عميلاً قديماً: وقت انتهاء الـaccess ووقت انتهاء
    // رمز التجديد، عشان العميل يجدّد استباقياً من غير ما يفك الـJWT
    DateTime? AccessTokenExpiresAtUtc = null,
    DateTime? RefreshTokenExpiresAtUtc = null,
    // حالة موافقة الحكيم على التسجيل: Approved / PendingApproval /
    // Rejected. المنتظر يتصفح ويتبرع كضيف بس لحد الموافقة.
    string RegistrationStatus = "Approved",
    string? RegistrationRejectedReason = null,
    // قرية ومحافظة التسجيل المحفوظة فعلًا على الحساب
    string? Village = null,
    string? Governorate = null
);
