namespace Tawasol.Application.DTOs.Users;

// رد رفع صورة البطاقة: الحالة الجديدة بس. مفيش مسار ملف في الرد،
// والصورة بتتقرا من /api/files أو /uploads بتوكن صاحبها أو الحكيم.
public record SubmitIdentityResponseDto(Guid UserId, string IdentityStatus);

// صف واحد في طابور مراجعة الهوية عند الحكيم: مين، وصورة البطاقة، وامتى قدّم
public record PendingIdentityDto(
    Guid UserId,
    string FullName,
    string PhoneNumber,
    string? IdentityImageUrl,
    string? IdentityImageContentType,
    DateTime? SubmittedAt);

// رد قرار الحكيم
public record ReviewIdentityResponseDto(Guid UserId, string IdentityStatus, string? RejectedReason);
