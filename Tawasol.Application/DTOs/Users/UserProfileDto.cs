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
        int TotalDonationsCount,
        List<string> Badges,
        // نفس الاسم اللي التطبيق بيقراه: canViewLogs
        bool CanViewLogs
    );
}
