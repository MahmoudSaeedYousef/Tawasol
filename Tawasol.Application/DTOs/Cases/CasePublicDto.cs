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
    string Status,
    // نفس أرقام التقدم الصريحة في CaseItemDto: محجوز مقبول غير مسلّم،
    // ومفتوح لتعهدات جديدة
    int ReservedAmount = 0,
    int RemainingAmount = 0);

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
    string? DefaultImageUrl = null,
    // مكان الحالة: محافظة وقرية/مركز. اختيارية، وبتظهر للزائر عشان
    // فلتر «قريب منك» يشتغل من غير تسجيل دخول.
    string? Governorate = null,
    string? Village = null,
    // صاحب الحالة: اللي فتحها. الحقل موجود في العقد بس، وقيمته null دايمًا
    // في رد الزائر: شيب «حالتي» مش بيظهر لغير المسجل، فمفيش داعي معرّف حساب
    // يتعرض لمستخدم مجهول. للمسجل الرد الكامل (CaseResponseDto) فيه createdBy.
    Guid? CreatedBy = null);
