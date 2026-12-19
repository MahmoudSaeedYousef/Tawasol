namespace Tawasol.Application.DTOs.Auth;

// طلب تسجيل في قائمة الحكيم: الاسم والرقم والقرية عشان يقرر، وحالة
// الهوية لو صاحب الطلب رفع بطاقته بدري.
public record RegistrationRequestDto(
    Guid Id,
    string FullName,
    string PhoneNumber,
    string? Governorate,
    string? Village,
    string RegistrationStatus,
    string? RegistrationRejectedReason,
    string IdentityStatus,
    DateTime CreatedAt);

// طلب استرداد كلمة سر في قائمة الحكيم.
public record PasswordResetRequestDto(
    Guid Id,
    Guid UserId,
    string FullName,
    string PhoneNumber,
    string? Village,
    string Status,
    DateTime RequestedAtUtc);

// نتيجة موافقة الحكيم على الاسترداد: الرابط بيطلع مرة واحدة هنا
// بس عشان الحكيم يبعته للمستخدم واتساب، وبيتخزن هاشه بس على
// السيرفر. الرفض بيرجع الحقول فاضية مع Status=Rejected.
public record PasswordResetApprovalDto(
    Guid RequestId,
    string Status,
    string? ResetToken,
    string? ResetPath,
    DateTime? ExpiresAtUtc);

// فحص رابط الاسترداد قبل ما المستخدم يكتب كلمة السر الجديدة:
// Expired=true معناها المهلة خلصت ولازم طلب جديد.
public record PasswordResetValidateDto(bool Valid, bool Expired);
