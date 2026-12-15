using Tawasol.Application.DTOs.Cases;
using Tawasol.Domain.Entities;

namespace Tawasol.Application.Common.Security;

// حجب بيانات الحالة الحساسة من الرد نفسه، مش إخفاء في الشاشة بس.
// تقارير البحث وبيانات المستفيد الحساسة (التواصل، الدخل، أرقام الملفات
// والقضايا، وأي مفتاح ExtraDetails غير عام) بتظهر لثلاثة بس: الحكيم،
// صاحب الحالة، والباحث المسؤول عنها (الحالة في مراحل البحث، أو هو اللي
// كتب تقريرها)، مهما كانت أعلام HideName/HideContact.
// الاستثناء الوحيد هو الاسم، بقرار محمود 2026-12-15: ظهوره لغير المختصين
// بيتبع اختيار الحكيم أثناء المراجعة — لو ساب الاسم ظاهر (HideName مقفول)
// يظهر عادي، ولو فعّل الإخفاء (HideName مفتوح) يختفي. الاسم منفصل عن
// بيانات التواصل، اللي بتفضل محمية في الحالتين.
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

    // المفاتيح العامة الوحيدة اللي تعدي لغير المختصين من ExtraDetails،
    // غير اسم المستفيد اللي بيتبع HideName. أي مفتاح تاني (تليفون، دخل،
    // رقم ملف طبي، اسم دائن، رقم قضية، صلة القرابة، أو أي مفتاح جديد
    // يضيفه الموبايل) بيتحجب افتراضياً لحد ما يتضاف هنا صراحة بعد
    // مراجعة خصوصيته.
    public static readonly string[] PublicExtraDetailKeys =
    {
        "aidType",
        "familyMembers",
        "housingStatus",
        "HospitalName",
        "TreatmentType",
        "InvoiceAmount",
        "DueDate",
        "SettlementAmount"
    };

    // هل المشاهد ده من اللي يشوفوا البيانات الحساسة للحالة دي بعينها؟
    public static bool CanSeeSensitiveDetails(Case @case, Guid? viewerId, string? role)
    {
        if (CaseAccess.IsHakim(role)) return true;
        if (viewerId.HasValue && @case.CreatedBy == viewerId.Value) return true;
        if (!CaseAccess.IsResearcher(role)) return false;

        // الباحث المسؤول: الحالة لسه في نطاق شغله، أو هو صاحب تقرير عليها.
        // باحث مالوش علاقة بحالة منشورة بيتعامل كمستخدم عادي.
        return CaseAccess.ResearchStatuses.Contains(@case.Status)
            || (viewerId.HasValue
                && @case.VerificationReports.Any(r => r.ResearcherId == viewerId.Value));
    }

    // تطبيق الحجب حسب المشاهد والحالة. ده المسار اللي الهاندلرز تناديه.
    // الاسم لغير المختصين بيتبع HideName اللي الحكيم ضبطه على الحالة.
    public static void Apply(CaseResponseDto dto, Case @case, Guid? viewerId, string? role)
    {
        if (CanSeeSensitiveDetails(@case, viewerId, role)) return;
        Mask(dto, @case.HideName);
    }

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

    // الحجب لغير المختصين. التقارير وبيانات التواصل والتفاصيل الحساسة
    // بتتشال في كل الأحوال، والاسم بس هو اللي بيتبع hideName.
    // القيمة الافتراضية hideName = true عشان أي مناداة مباشرة من غير
    // حالة تفضل آمنة وتحجب الاسم.
    public static void Mask(CaseResponseDto dto, bool hideName = true)
    {
        // تقارير البحث الميدانية وروابط صورها: للحكيم وصاحب الحالة
        // والباحث المسؤول بس، فبتتشال من الرد نفسه لأي حد تاني.
        dto.VerificationReports = [];

        // ملاحظة الإقفال داخلية، فبتتشال من الرد نفسه.
        dto.CompletionNote = null;

        // ExtraDetails: المفاتيح العامة بس، واسم المستفيد لو الحكيم سابه
        // ظاهر. بيانات التواصل وباقي التفاصيل الحساسة محجوبة مهما كانت
        // الأعلام، لأنها مش في الـallowlist أصلاً.
        var publicKeys = new HashSet<string>(PublicExtraDetailKeys, StringComparer.OrdinalIgnoreCase);
        dto.ExtraDetails = (dto.ExtraDetails ?? new Dictionary<string, string>())
            .Where(pair => publicKeys.Contains(pair.Key)
                || (!hideName && string.Equals(pair.Key, NameKey, StringComparison.OrdinalIgnoreCase)))
            .ToDictionary(pair => pair.Key, pair => pair.Value);

        // اسم مقدم الطلب بيتبع نفس اختيار الحكيم: لو فعّل إخفاء الاسم
        // يتشال من هنا كمان (الطالب ممكن يكون المستفيد نفسه)، ولو سابه
        // ظاهر يفضل ظاهر عادي.
        if (hideName)
            dto.CreatorName = string.Empty;
    }
}
