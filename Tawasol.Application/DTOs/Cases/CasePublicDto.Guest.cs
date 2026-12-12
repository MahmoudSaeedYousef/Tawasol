using Tawasol.Domain.Enums;

namespace Tawasol.Application.DTOs.Cases;

// الجزء الخاص بشكل الزائر من عرض الحالة العام.
// الحقول دي مش موجودة في الشكل القديم، ومحمود وافق إنها تظهر لغير المسجل:
// المتعهد بيه والمتبقي وإعلان انتظار التأكيد وعدد المتبرعين والاستعجال.
// وكمان روابط الصور بتتحول من /uploads المحمي لمسار الصور العام المقيد بالحالة
// (/c/{id}/images/{attachmentId})، والصور بس: أي PDF أو أصل مطموس مش بيدخل.
public partial record CasePublicDto
{
    public decimal PledgedAmount { get; init; }

    public decimal RemainingToPledge { get; init; }

    public bool IsAwaitingConfirmation { get; init; }

    public int DonorsCount { get; init; }

    public bool IsUrgent { get; init; }

    public CasePublicDto WithGuestView(CaseResponseDto source)
    {
        var images = source.Attachments
            .Where(IsPublicImage)
            .ToList();

        var defaultImage = images.FirstOrDefault(a => a.IsDefault) ?? images.FirstOrDefault();

        return this with
        {
            AttachmentUrls = images.Select(a => PublicImageUrl(a.Id)).ToList(),
            DefaultImageUrl = defaultImage is null ? null : PublicImageUrl(defaultImage.Id),
            // المتعهد بيه من التبرعات المعلقة (المابينج بيحطه في المصدر)، والمتبقي
            // وإعلان التأكيد محسوبين من نفس الرقم عشان مايتناقضوش
            PledgedAmount = source.PledgedAmount,
            RemainingToPledge = Math.Max(0, source.TargetAmount - source.PledgedAmount),
            IsAwaitingConfirmation = source.Status == nameof(CaseStatus.Published)
                && source.TargetAmount > 0
                && source.PledgedAmount >= source.TargetAmount,
            DonorsCount = source.DonorsCount,
            IsUrgent = source.IsUrgent
        };
    }

    private string PublicImageUrl(Guid attachmentId) => $"/c/{Id}/images/{attachmentId}";

    private static bool IsPublicImage(CaseAttachmentDto attachment) =>
        !string.IsNullOrWhiteSpace(attachment.ContentType)
        && attachment.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
}
