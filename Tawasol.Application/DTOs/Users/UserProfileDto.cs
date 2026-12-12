using System.Collections.Generic;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.DTOs.Users
{
    public record UserProfileDto(
        Guid Id,
        string FullName,
        string PhoneNumber,
        int Points,
        string Title,
        string Role,
        // حالة تأكيد الهوية (صورة البطاقة) وسبب الرفض لو موجود.
        // صورة البطاقة نفسها مش بتظهر في أي رد، مسارها بس اللي محفوظ على المستخدم.
        string IdentityStatus,
        string? IdentityRejectedReason,
        int TotalDonationsCount,
        List<string> Badges,
        // نفس الاسم اللي التطبيق بيقراه: canViewLogs
        bool CanViewLogs
    );
}
