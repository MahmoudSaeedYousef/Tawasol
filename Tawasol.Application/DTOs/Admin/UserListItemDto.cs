namespace Tawasol.Application.DTOs.Admin;

// صف واحد في صفحة المستخدمين: البيانات اللي الحكيم محتاجها عشان يعدّل أو يعطّل.
public record UserListItemDto(
    Guid Id,
    string FullName,
    string PhoneNumber,
    string? Role,
    bool IsActive,
    int Points,
    int VerifiedDeliveriesCount,
    DateTime CreatedAt);
