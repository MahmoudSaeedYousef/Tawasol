namespace Tawasol.Application.DTOs.Admin;

// صف واحد في صفحة المستخدمين: البيانات اللي الحكيم محتاجها عشان يعدّل أو يعطّل.
public record UserListItemDto(
    Guid Id,
    string FullName,
    string PhoneNumber,
    string? Role,
    // حالة تأكيد الهوية (NotSubmitted/Pending/Verified/Rejected) للحكيم
    string IdentityStatus,
    // آخر نشاط (دخول أو تجديد توكن)، وسبب التعطيل لو الحساب موقوف
    DateTime? LastActiveAt,
    string? SuspensionReason,
    bool IsActive,
    int Points,
    int VerifiedDeliveriesCount,
    DateTime CreatedAt,
    // حالة موافقة الحكيم على التسجيل وقرية التسجيل
    string RegistrationStatus = "Approved",
    string? Village = null);
