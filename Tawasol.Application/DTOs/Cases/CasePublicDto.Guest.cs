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

    // مجاميع تقدم البنود العينية على مستوى الحالة، زي CaseResponseDto
    public int ItemsTargetAmount { get; init; }

    public int ItemsReservedAmount { get; init; }

    public int ItemsFulfilledAmount { get; init; }

    public int ItemsRemainingAmount { get; init; }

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
            // المتبقي وانتظار التأكيد من حساب الحالة نفسه (الهدف ناقص
            // المحصّل والمتعهد بيه، ومتعهد الضيف محجوز فيه)، مش إعادة
            // حساب من المتعهد المعروض اللي بيستثني الضيف قبل التأكيد.
            RemainingToPledge = source.RemainingToPledge,
            IsAwaitingConfirmation = source.IsAwaitingConfirmation,
            DonorsCount = source.DonorsCount,
            IsUrgent = source.IsUrgent,
            ItemsTargetAmount = source.ItemsTargetAmount,
            ItemsReservedAmount = source.ItemsReservedAmount,
            ItemsFulfilledAmount = source.ItemsFulfilledAmount,
            ItemsRemainingAmount = source.ItemsRemainingAmount
        };
    }

    private string PublicImageUrl(Guid attachmentId) => $"/c/{Id}/images/{attachmentId}";

    // صورة عامة للزائر: صورة عرض بس. مستند الإثبات (Evidence) عمره
    // ما يدخل عرض الزائر حتى لو كان صورة أو مختاراً غلافاً قديماً.
    private static bool IsPublicImage(CaseAttachmentDto attachment) =>
        !string.Equals(attachment.Kind, "Evidence", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(attachment.ContentType)
        && attachment.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
}
