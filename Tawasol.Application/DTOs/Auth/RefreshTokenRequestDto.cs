namespace Tawasol.Application.DTOs.Auth;

// جسم /api/auth/refresh. الشكل القديم { expiredToken, refreshToken }
// لسه مقبول: expiredToken اختياري وبيتجاهل بعد التحقق من إن صاحبه هو
// صاحب الرمز، وصاحب الجلسة بيتعرف من صف الرمز نفسه. deviceId اختياري
// كذلك، والعميل القديم اللي ما بيبعتوش بيتجدد عادي.
public record RefreshTokenRequestDto(
    string RefreshToken,
    string? ExpiredToken = null,
    string? DeviceId = null);
