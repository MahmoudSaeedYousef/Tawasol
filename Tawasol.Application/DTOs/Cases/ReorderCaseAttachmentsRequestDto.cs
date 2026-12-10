namespace Tawasol.Application.DTOs.Cases;

/// <summary>
/// ترتيب صور الحالة: كل معرّفات الصور بالترتيب المطلوب، من غير تكرار أو نقص.
/// </summary>
public class ReorderCaseAttachmentsRequestDto
{
    public List<Guid> AttachmentIds { get; set; } = [];
}
