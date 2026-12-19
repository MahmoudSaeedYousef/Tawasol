using System.Collections.Generic;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.DTOs.Users
{
    public record UserProfileDto(
        Guid Id,
        string FullName,
        string PhoneNumber,
        // تاريخ إنشاء الحساب (انضمام المستخدم) بتوقيت UTC
        DateTime CreatedAt,
        int Points,
        string Title,
        string Role,
        // حالة تأكيد الهوية (صورة البطاقة) وسبب الرفض لو موجود.
        // صورة البطاقة نفسها مش بتظهر في أي رد، مسارها بس اللي محفوظ على المستخدم.
        string IdentityStatus,
        string? IdentityRejectedReason,
        int TotalDonationsCount,
        List<string> Badges,
        // وقت آخر قرار على صورة البطاقة (قبول أو رفض). null = لسه ماتراجعتش.
        DateTime? IdentityReviewedAt,
        // نفس الاسم اللي التطبيق بيقراه: canViewLogs
        bool CanViewLogs,
        // مكان المستخدم (اختياري): محافظة وقرية/مركز، لفلتر «قريب منك» في الموبايل
        string? Governorate = null,
        string? Village = null,
        // حالة موافقة الحكيم على التسجيل وسبب الرفض لو موجود
        string RegistrationStatus = "Approved",
        string? RegistrationRejectedReason = null
    );
}
