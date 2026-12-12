namespace Tawasol.Application.Common.Security;

// اسم المتبرع أو المتعهد: الافتراضي ظاهر، والمتبرع هو اللي بيفعّل إخفاء هويته.
// الحكيم وصاحب التبرع بيشوفوا الاسم الحقيقي دايماً، وأي حد تاني بياخد النص البديل.
// المبلغ والكمية بيفضلوا ظاهرين في الحالتين.
public static class DonorVisibility
{
    // النص اللي بياخده اللي مش مصرح له بدل الاسم
    public const string AnonymousDonationLabel = "تبرع جديد بـ";
    public const string AnonymousPledgeLabel = "تعهد جديد بـ";

    // الاسم الحقيقي: للحكيم، ولصاحب التبرع نفسه، ولأي تبرع مش مخفي
    public static bool SeesRealName(bool isAnonymous, Guid? donorId, Guid? viewerId, string? viewerRole)
    {
        if (!isAnonymous)
            return true;

        if (CaseAccess.IsHakim(viewerRole))
            return true;

        // تبرع ضيف مالوش صاحب حساب، فالاسم بيظهر للحكيم بس
        return donorId.HasValue && viewerId.HasValue && viewerId.Value == donorId.Value;
    }

    // الاسم الجاهز للعرض: الحقيقي أو النص البديل حسب النوع (مالي / عيني)
    public static string ResolveName(
        bool isAnonymous,
        string? donorName,
        bool isInKind,
        Guid? donorId,
        Guid? viewerId,
        string? viewerRole)
    {
        if (SeesRealName(isAnonymous, donorId, viewerId, viewerRole))
            return donorName ?? string.Empty;

        return isInKind ? AnonymousPledgeLabel : AnonymousDonationLabel;
    }
}
