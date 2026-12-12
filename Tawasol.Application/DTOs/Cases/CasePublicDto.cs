namespace Tawasol.Application.DTOs.Cases;

// عرض عام للقضية: للزائر غير المسجل فقط.
// مفيش أسماء (منشئ أو متبرع)، ولا ملاحظات الباحث، ولا ExtraDetails، ولا أي معرّفات داخلية.
public record CasePublicItemDto(
    string Name,
    string Description,
    string Type,
    int TargetAmount,
    int PledgedAmount,
    int FulfilledAmount,
    string Status);

public partial record CasePublicDto(
    Guid Id,
    string Title,
    string Description,
    decimal TargetAmount,
    decimal CollectedAmount,
    string Status,
    string CaseType,
    DateTime CreatedAt,
    DateTime? LastModifiedAt,
    List<string> AttachmentUrls,
    List<CasePublicItemDto> Items,
    DateTime? Deadline = null,
    bool HideName = false,
    bool HideContact = false,
    DateTime? FulfilledAt = null,
    string? DefaultImageUrl = null);
