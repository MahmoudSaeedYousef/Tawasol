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
    DateTime? RefreshTokenExpiresAtUtc = null
);
