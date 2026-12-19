namespace Tawasol.Application.DTOs.Donations;

public record DonationHistoryDto(
    Guid Id,
    string Type, // "Financial" or "InKind"
    decimal? Amount,
    string Status,
    DateTime Date,
    string? CaseTitle,
    string? ItemName,
    string? DeliveryPhotoUrl,
    Guid? CaseId = null,        // الحالة اللي التبرع عليها، عشان التطبيق يفتحها من السجل
    Guid? CaseItemId = null,    // بند الحالة للتبرع العيني، عشان يفتح البند
    string? ReceiptUrl = null,  // إيصال التبرع المالي لو المتبرع رفعه
    DateTime? ConfirmDeadline = null, // آخر وقت لتأكيد التحويل (للتعهدات المعلقة)
    int? HoursLeftToConfirm = null,   // الساعات الباقية للتأكيد
    string? Purpose = null,           // غرض التبرع المالي زي ما اختاره المتبرع
    // تعليق عملية الدفع لنقص مرفقات: الناقص ومهلة الإكمال
    bool IsSuspended = false,
    string? SuspensionReason = null,
    DateTime? CompletionDeadlineUtc = null
);
