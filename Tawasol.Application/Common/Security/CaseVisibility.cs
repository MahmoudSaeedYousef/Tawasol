using Tawasol.Application.DTOs.Cases;
using Tawasol.Domain.Entities;

namespace Tawasol.Application.Common.Security;

// حجب بيانات الحالة الحساسة من الرد نفسه، مش إخفاء في الشاشة بس.
// تقارير البحث وبيانات المستفيد (الاسم، التواصل، الدخل، أرقام الملفات والقضايا،
// وأي مفتاح ExtraDetails غير عام) بتظهر لثلاثة بس: الحكيم، صاحب الحالة،
// والباحث المسؤول عنها (الحالة في مراحل البحث، أو هو اللي كتب تقريرها).
// أي مستخدم مسجل عادي أو زائر بيستلم العرض العام الآمن بس، مهما كانت
// أعلام HideName/HideContact، لأن الافتراضي بتاعها مقفول.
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

    // المفاتيح العامة الوحيدة اللي تعدي لغير المختصين من ExtraDetails.
    // أي مفتاح تاني (اسم، تليفون، دخل، رقم ملف طبي، اسم دائن، رقم قضية،
    // صلة القرابة، أو أي مفتاح جديد يضيفه الموبايل) بيتحجب افتراضياً لحد
    // ما يتضاف هنا صراحة بعد مراجعة خصوصيته.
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
    public static void Apply(CaseResponseDto dto, Case @case, Guid? viewerId, string? role)
    {
        if (CanSeeSensitiveDetails(@case, viewerId, role)) return;
        Mask(dto);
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

    // الحجب الكامل لغير المختصين. مناداة مباشرة من غير Apply آمنة برضه:
    // التقارير والبيانات الحساسة بتتشال في كل الأحوال.
    public static void Mask(CaseResponseDto dto)
    {
        // تقارير البحث الميدانية وروابط صورها: للحكيم وصاحب الحالة
        // والباحث المسؤول بس، فبتتشال من الرد نفسه لأي حد تاني.
        dto.VerificationReports = [];

        // ملاحظة الإقفال داخلية، فبتتشال من الرد نفسه.
        dto.CompletionNote = null;

        // ExtraDetails: المفاتيح العامة بس، والباقي محجوب مهما كانت
        // أعلام HideName/HideContact.
        var publicKeys = new HashSet<string>(PublicExtraDetailKeys, StringComparer.OrdinalIgnoreCase);
        dto.ExtraDetails = (dto.ExtraDetails ?? new Dictionary<string, string>())
            .Where(pair => publicKeys.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value);

        // اسم مقدم الطلب: لو الطالب هو المستفيد نفسه، الاسم بيفضل ظاهر
        // من هنا حتى لو اسم المستفيد اتحجب، فبيتشال معاه لغير المختصين.
        dto.CreatorName = string.Empty;
    }
}
