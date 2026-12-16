using System.Globalization;
using FluentValidation;
using Tawasol.Application.Common.Cases;
using Tawasol.Application.Common.Idempotency;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Features.Cases.Commands.CreateCase;

// تحقق إنشاء الحالة (قرارات 2026-12-16): كل رفض هنا بيطلع 400 برسالة
// عربية من ValidationBehavior، ومفيش تجاوز من الـAPI مباشرة: نوع حقيقي،
// اتساق نوع↔مبلغ↔بنود، حدود مبلغ/طول/عدد، ExtraDetails بمفاتيح معروفة
// بس، ملفات غير فارغة وبحد إجمالي، إقرار موافقة، وتواصل وعنوان إجباريان.
public class CreateCaseCommandValidator : AbstractValidator<CreateCaseCommand>
{
    public const decimal MaxTargetAmount = 500_000m;
    public const decimal MinTargetAmount = 1m;
    public const int MaxFiles = 10;
    public const int MaxItems = 50;
    public const int MaxTitleLength = 200;
    public const int MaxDescriptionLength = 4000;

    // مفاتيح ExtraDetails المسموحة بس. أي مفتاح تاني مرفوض، ما عدا
    // المحذوفة/القديمة اللي بتتشال في الـhandler من غير رفض (مصدر
    // الدخل وحالة السكن وبيانات التواصل القديمة جوه ExtraDetails).
    private static readonly HashSet<string> AllowedExtraKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "beneficiaryName",
        "relationToCase",
        "familyMembers",
        "aidType",
        CaseTypeFields.Medical.HospitalName,
        CaseTypeFields.Medical.TreatmentType,
        CaseTypeFields.Medical.FileNumber,
        CaseTypeFields.Medical.InvoiceAmount,
        CaseTypeFields.Debt.CreditorName,
        CaseTypeFields.Debt.CaseNumber,
        CaseTypeFields.Debt.DueDate,
        CaseTypeFields.Debt.SettlementAmount
    };

    private static readonly HashSet<string> StrippedExtraKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "incomeSource",
        "housingStatus",
        "beneficiaryContact",
        "beneficiaryAddress",
        "phone",
        "beneficiaryPhone",
        "contactPhone",
        "whatsapp",
        "address"
    };

    private static readonly string[] MedicalKeys =
    {
        CaseTypeFields.Medical.HospitalName,
        CaseTypeFields.Medical.TreatmentType,
        CaseTypeFields.Medical.FileNumber,
        CaseTypeFields.Medical.InvoiceAmount
    };

    private static readonly string[] DebtKeys =
    {
        CaseTypeFields.Debt.CreditorName,
        CaseTypeFields.Debt.CaseNumber,
        CaseTypeFields.Debt.DueDate,
        CaseTypeFields.Debt.SettlementAmount
    };

    public CreateCaseCommandValidator()
    {
        RuleFor(v => v.Title)
            .NotEmpty().WithMessage("العنوان مطلوب.")
            .Must(t => t is null || t.Trim().Length <= MaxTitleLength)
            .WithMessage($"العنوان لا يمكن أن يتجاوز {MaxTitleLength} حرف.");

        RuleFor(v => v.Description)
            .NotEmpty().WithMessage("الوصف مطلوب.")
            .Must(d => d is null || d.Trim().Length <= MaxDescriptionLength)
            .WithMessage($"الوصف لا يمكن أن يتجاوز {MaxDescriptionLength} حرف.");

        // نوع حقيقي بس: All و99 و-1 مرفوضين، مش بيعدوا كحالة وهمية.
        RuleFor(v => v.CaseType)
            .Must(t => t is CaseItemType.Monetary or CaseItemType.PhysicalItem
                or CaseItemType.DebtType or CaseItemType.HospitalityType)
            .WithMessage("نوع الحالة غير صحيح.");

        // إقرار مقدّم الحالة إنه أخذ موافقة المستفيد: إجباري.
        RuleFor(v => v.ConsentAcknowledged)
            .Equal(true)
            .WithMessage("لازم تأكد إنك أخدت موافقة المستفيد على تقديم الحالة.");

        // وسيلة التواصل والعنوان إجباريان في كل الحالات.
        RuleFor(v => v.BeneficiaryContact)
            .NotEmpty().WithMessage("وسيلة تواصل المستفيد مطلوبة.")
            .Must(c => c is null || c.Trim().Length is >= 3 and <= 100)
            .WithMessage("وسيلة تواصل المستفيد لازم تكون بين 3 و100 حرف.");

        RuleFor(v => v.BeneficiaryAddress)
            .NotEmpty().WithMessage("عنوان المستفيد مطلوب.")
            .Must(a => a is null || a.Trim().Length is >= 3 and <= 500)
            .WithMessage("عنوان المستفيد لازم يكون بين 3 و500 حرف.");

        RuleFor(v => v.IdempotencyKey)
            .Must(IdempotencyKey.IsValid)
            .WithMessage("مفتاح منع التكرار (Idempotency-Key) غير صالح.");

        RuleFor(v => v.Governorate)
            .Must(g => g is null || g.Trim().Length <= 100)
            .WithMessage("المحافظة أطول من 100 حرف.");

        RuleFor(v => v.Village)
            .Must(g => g is null || g.Trim().Length <= 100)
            .WithMessage("القرية أطول من 100 حرف.");

        RuleFor(v => v.Latitude)
            .InclusiveBetween(-90, 90)
            .WithMessage("خط العرض غير صحيح.");

        RuleFor(v => v.Longitude)
            .InclusiveBetween(-180, 180)
            .WithMessage("خط الطول غير صحيح.");

        // المبلغ: المالية والطبية والغارمات مبلغ حقيقي بين 1 و500,000
        // وبمنزلتين عشريتين بالكتير (كسر 0.001 ما يبقاش هدف صفر).
        // العينية مبلغها صفر والبنود هي الاحتياج.
        When(v => v.CaseType is CaseItemType.Monetary or CaseItemType.DebtType
            or CaseItemType.HospitalityType, () =>
        {
            RuleFor(v => v.TargetAmount)
                .GreaterThanOrEqualTo(MinTargetAmount)
                .WithMessage("المبلغ المطلوب لازم يكون جنيه واحد على الأقل.")
                .LessThanOrEqualTo(MaxTargetAmount)
                .WithMessage("المبلغ المطلوب لا يمكن أن يتجاوز 500,000 جنيه.")
                .Must(HasAtMostTwoDecimals)
                .WithMessage("المبلغ المطلوب بمنزلتين عشريتين بالكتير.");

            RuleFor(v => v.CaseItemsJson)
                .Must((command, _) => !command.TryGetCaseItems(out var items) || items.Count == 0)
                .WithMessage("البنود العينية للحالات العينية بس.");
        });

        When(v => v.CaseType == CaseItemType.PhysicalItem, () =>
        {
            RuleFor(v => v.TargetAmount)
                .Equal(0m)
                .WithMessage("الحالة العينية مالهاش مبلغ مستهدف؛ الاحتياج في البنود.");

            RuleFor(v => v.CaseItemsJson)
                .Must((command, _) => !command.TryGetCaseItems(out var items) || items.Count >= 1)
                .WithMessage("الحالة العينية لازم تشمل بند واحد على الأقل.");
        });

        // بنود عينية سليمة الشكل والحدود (اسم طويل كان بيوقع الحفظ 500).
        RuleFor(v => v.CaseItemsJson)
            .Must((command, _) => command.TryGetCaseItems(out List<CaseItemRequest> _))
            .WithMessage("صيغة بنود الحالة غير صحيحة.")
            .Must((command, _) => !command.TryGetCaseItems(out var items) || items.Count <= MaxItems)
            .WithMessage($"أقصى عدد بنود للحالة {MaxItems} بند.")
            .Must((command, _) => !command.TryGetCaseItems(out var items) || items.All(IsValidItem))
            .WithMessage("كل بند لازم يكون له اسم (200 حرف بالكتير) وكمية بين 1 و10,000 وتكلفة تقديرية بين صفر و500,000 بمنزلتين عشريتين بالكتير.");

        // ExtraDetails: JSON سليم الشكل، مفاتيح معروفة بس، وقيم محدودة.
        RuleFor(v => v.ExtraDetailsJson)
            .Must((command, _) => command.TryGetExtraDetails(out Dictionary<string, string> _))
            .WithMessage("صيغة البيانات الإضافية غير صحيحة.")
            .Must(json => json is null || json.Length <= 8192)
            .WithMessage("البيانات الإضافية أكبر من اللازم.")
            .Must((command, _) => !command.TryGetExtraDetails(out var details)
                || details.Keys.All(k => AllowedExtraKeys.Contains(k) || StrippedExtraKeys.Contains(k)))
            .WithMessage("فيه بيانات إضافية مش معروفة في الطلب.")
            .Must((command, _) => !command.TryGetExtraDetails(out var details)
                || details.Values.All(value => value is null || value.Trim().Length <= 500))
            .WithMessage("فيه قيمة في البيانات الإضافية أطول من اللازم.")
            .Must((command, _) => !command.TryGetExtraDetails(out var details)
                || IsValidFamilyMembers(details))
            .WithMessage("عدد أفراد الأسرة لازم يكون رقم بين 1 و50.")
            .Must((command, _) => !command.TryGetExtraDetails(out var details)
                || TypeKeysMatch(command.CaseType, details))
            .WithMessage("بيانات النوع المرسلة مش مطابقة لنوع الحالة.");

        // الملفات: إجمالي 10 بكل الأسماء، ومفيش ملف فارغ أو بلا اسم.
        RuleFor(v => v.DisplayImages)
            .Must((command, _) => command.AllFiles.Count <= MaxFiles)
            .WithMessage($"أقصى عدد ملفات للحالة {MaxFiles} ملفات إجمالاً (صور عرض ومستندات إثبات).")
            .Must((command, _) => command.AllFiles.All(f =>
                f is not null && f.Length > 0 && !string.IsNullOrWhiteSpace(f.FileName)))
            .WithMessage("فيه ملف فارغ في المرفقات؛ ارفع ملف سليم أو شيله.");

        // الحالة الطبية: اسم المستشفى ونوع العلاج ورقم الملف ومبلغ
        // الفاتورة، ومستند إثبات (الفاتورة)، والمطلوب ما يزيدش عنها.
        When(v => v.CaseType == CaseItemType.HospitalityType, () =>
        {
            RuleFor(v => v.ExtraDetailsJson)
                .Must((command, _) => HasValue(command.ExtraDetails, CaseTypeFields.Medical.HospitalName))
                .WithMessage("الحالات الطبية يجب أن تشمل اسم المستشفى.")
                .Must((command, _) => HasValue(command.ExtraDetails, CaseTypeFields.Medical.TreatmentType))
                .WithMessage("الحالات الطبية يجب أن تشمل نوع العلاج.")
                .Must((command, _) => HasValue(command.ExtraDetails, CaseTypeFields.Medical.FileNumber))
                .WithMessage("الحالات الطبية يجب أن تشمل رقم الملف.")
                .Must((command, _) => TryGetAmount(command.ExtraDetails,
                    CaseTypeFields.Medical.InvoiceAmount, out var invoice)
                    && invoice >= MinTargetAmount && invoice <= 10_000_000m
                    && HasAtMostTwoDecimals(invoice))
                .WithMessage("مبلغ الفاتورة أو الروشتة مطلوب ولازم يكون رقماً صحيحاً أكبر من صفر.")
                .Must((command, _) => !TryGetAmount(command.ExtraDetails,
                        CaseTypeFields.Medical.InvoiceAmount, out var invoice)
                    || command.TargetAmount <= invoice)
                .WithMessage("المبلغ المطلوب ما ينفعش يزيد عن مبلغ الفاتورة.");

            RuleFor(v => v.EvidenceDocuments)
                .Must((command, _) => command.EffectiveEvidenceDocuments.Count >= 1)
                .WithMessage("مستند الفاتورة أو الروشتة مطلوب للحالة الطبية (evidenceDocuments).");
        });

        // حالة الغارمات: اسم الدائن ورقم القضية وتاريخ الاستحقاق ومبلغ
        // السداد، ومستند إثبات السداد، والمطلوب مطابق لمبلغ المستند.
        When(v => v.CaseType == CaseItemType.DebtType, () =>
        {
            RuleFor(v => v.ExtraDetailsJson)
                .Must((command, _) => HasValue(command.ExtraDetails, CaseTypeFields.Debt.CreditorName))
                .WithMessage("حالات الغارمات يجب أن تشمل اسم الدائن.")
                .Must((command, _) => HasValue(command.ExtraDetails, CaseTypeFields.Debt.CaseNumber))
                .WithMessage("حالات الغارمات يجب أن تشمل رقم القضية أو الملف.")
                .Must((command, _) => IsValidDate(command.ExtraDetails, CaseTypeFields.Debt.DueDate))
                .WithMessage("تاريخ الاستحقاق مطلوب ولازم يكون تاريخ صحيح (yyyy-MM-dd).")
                .Must((command, _) => TryGetAmount(command.ExtraDetails,
                    CaseTypeFields.Debt.SettlementAmount, out var settlement)
                    && settlement >= MinTargetAmount && settlement <= MaxTargetAmount
                    && HasAtMostTwoDecimals(settlement))
                .WithMessage("مبلغ السداد مطلوب ولازم يكون رقماً صحيحاً بين جنيه و500,000 جنيه.")
                .Must((command, _) => !TryGetAmount(command.ExtraDetails,
                        CaseTypeFields.Debt.SettlementAmount, out var settlement)
                    || command.TargetAmount == settlement)
                .WithMessage("المبلغ المطلوب لازم يكون مطابق لمبلغ السداد الموجود في المستند.");

            RuleFor(v => v.EvidenceDocuments)
                .Must((command, _) => command.EffectiveEvidenceDocuments.Count >= 1)
                .WithMessage("مستند إثبات السداد مطلوب لحالة الغارمات (evidenceDocuments).");
        });
    }

    private static bool IsValidItem(CaseItemRequest? item) =>
        item is not null
        && !string.IsNullOrWhiteSpace(item.Name)
        && item.Name.Trim().Length <= 200
        && item.TargetAmount is >= 1 and <= 10_000
        && item.EstimatedCost is >= 0 and <= MaxTargetAmount
        && HasAtMostTwoDecimals(item.EstimatedCost);

    private static bool HasAtMostTwoDecimals(decimal amount) =>
        decimal.Round(amount, 2) == amount;

    private static bool IsValidFamilyMembers(Dictionary<string, string> details)
    {
        if (!details.TryGetValue("familyMembers", out var raw)
            || string.IsNullOrWhiteSpace(raw))
            return true;

        return int.TryParse(raw.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            && count is >= 1 and <= 50;
    }

    // مفاتيح الطبية للطبية بس ومفاتيح الغارمات للغارمات بس (القيم
    // الفاضية بتتتجاهل، لأنها بتتشال قبل الحفظ أصلاً).
    private static bool TypeKeysMatch(CaseItemType caseType, Dictionary<string, string> details)
    {
        bool HasAny(string[] keys) => keys.Any(k => HasValue(details, k));

        return caseType switch
        {
            CaseItemType.HospitalityType => !HasAny(DebtKeys),
            CaseItemType.DebtType => !HasAny(MedicalKeys),
            _ => !HasAny(MedicalKeys) && !HasAny(DebtKeys)
        };
    }

    // قيمة نصية موجودة فعلاً (مش فاضية ولا مسافات)، من غير حساسية لحالة الأحرف
    private static bool HasValue(Dictionary<string, string> details, string key) =>
        TryGetValue(details, key, out var value) && !string.IsNullOrWhiteSpace(value);

    private static bool TryGetValue(Dictionary<string, string> details, string key, out string? value)
    {
        foreach (var pair in details)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                value = pair.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    // مبلغ كنص أكبر من صفر (بأرقام لاتينية زي ما الموبايل بيبعت)
    private static bool TryGetAmount(Dictionary<string, string> details, string key, out decimal amount)
    {
        amount = 0;

        return TryGetValue(details, key, out var raw)
               && decimal.TryParse(raw?.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out amount)
               && amount > 0;
    }

    // تاريخ صحيح بصيغة ISO (مثال: 2026-12-31)
    private static bool IsValidDate(Dictionary<string, string> details, string key)
    {
        if (!TryGetValue(details, key, out var raw) || string.IsNullOrWhiteSpace(raw))
            return false;

        return DateTime.TryParseExact(raw.Trim(), "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }
}
