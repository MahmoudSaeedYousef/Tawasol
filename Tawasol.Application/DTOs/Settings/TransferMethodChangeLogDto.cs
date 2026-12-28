namespace Tawasol.Application.DTOs.Settings;

// سطر واحد في سجل تغييرات طرق التحويل، للحكيم: مين غيّر إيه وامتى،
// وبالحالة قبل وبعد. Old بـ null في الإضافة (مكنش فيه قبل).
public record TransferMethodChangeLogDto(
    Guid Id,
    Guid TransferMethodId,
    string Action,
    Guid? ActorId,
    DateTime ChangedAt,
    TransferMethodStateDto? Old,
    TransferMethodStateDto New);

public record TransferMethodStateDto(
    string Kind,
    string Number,
    string? RecipientName,
    string? NoteInstruction,
    bool IsEnabled,
    int DisplayOrder,
    string? PaymentLink = null);
