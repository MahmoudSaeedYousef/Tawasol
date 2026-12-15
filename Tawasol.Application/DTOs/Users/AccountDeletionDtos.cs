namespace Tawasol.Application.DTOs.Users;

// حالة طلب حذف الحساب: عقد الموبايل. status ثابتة "scheduled" طول
// فترة السماح، والتواريخ UTC بصيغة ISO في JSON.
public record AccountDeletionStatusDto(
    string Status,
    DateTime RequestedAt,
    DateTime ScheduledDeletionAt);

// نتيجة إلغاء طلب الحذف قبل التنفيذ.
public record AccountDeletionCancelledDto(string Status);
