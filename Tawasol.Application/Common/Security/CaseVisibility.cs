using Tawasol.Application.DTOs.Cases;

namespace Tawasol.Application.Common.Security;

// حجب بيانات الحالة: اسم المستفيد وبيانات التواصل بيتشالوا من الرد نفسه،
// مش بيتخبّوا في الشاشة بس. الحكيم والباحث بس بيشوفوا القيمة الحقيقية.
// القرار بيتحسب وقت القراءة من HideName و HideContact على الحالة.
public static class CaseVisibility
{
    // مفتاح اسم المستفيد في ExtraDetails.
    public const string NameKey = "beneficiaryName";

    // مفاتيح بيانات التواصل: الرقم والعنوان.
    public static readonly string[] ContactKeys =
    {
        "phone",
        "beneficiaryPhone",
        "contactPhone",
        "whatsapp",
        "address",
        "beneficiaryAddress"
    };

    // الحكيم والباحث بيشوفوا كل حاجة، وأي حد تاني بيتحجب عنه.
    public static bool SeesRealValues(string? role) =>
        CaseAccess.IsHakim(role) || CaseAccess.IsResearcher(role);

    // الإيصال مبيظهرش غير للحكيم: بيتشال من كل تبرع في الرد لأي حد تاني،
    // حتى لو المشاهد شايف الحالة. الملف نفسه كمان محمي في FileAccessService.
    public static void HideReceipts(CaseResponseDto dto, string? role)
    {
        if (CaseAccess.IsHakim(role)) return;

        foreach (var donation in dto.Donations)
        {
            donation.ReceiptUrl = null;
            donation.ReceiptContentType = null;
        }
    }

    public static void Mask(CaseResponseDto dto)
    {
        // ملاحظة الإقفال داخلية: للحكيم والباحث بس (ودي الدالة اللي بتتنادى
        // لكل حد تاني)، فبتتشال من الرد نفسه.
        dto.CompletionNote = null;

        if (dto.HideName)
        {
            dto.ExtraDetails = Without(dto.ExtraDetails, NameKey);

            // اسم مقدم الطلب: لو الطالب هو المستفيد نفسه، الاسم بيفضل ظاهر من
            // هنا حتى لو اسم المستفيد اتحجب، فبيتشال معاه.
            dto.CreatorName = string.Empty;
        }

        if (dto.HideContact)
            dto.ExtraDetails = Without(dto.ExtraDetails, ContactKeys);
    }

    private static Dictionary<string, string> Without(
        Dictionary<string, string>? source,
        params string[] keys)
    {
        var set = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);

        return (source ?? new Dictionary<string, string>())
            .Where(pair => !set.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
    }
}
