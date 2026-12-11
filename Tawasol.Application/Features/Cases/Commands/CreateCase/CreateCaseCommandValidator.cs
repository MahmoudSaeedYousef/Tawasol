using System.Globalization;
using System.Text.Json;
using FluentValidation;
using Tawasol.Application.Common.Cases;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Features.Cases.Commands.CreateCase;

public class CreateCaseCommandValidator : AbstractValidator<CreateCaseCommand>
{
    public CreateCaseCommandValidator()
    {
        RuleFor(v => v.Title)
            .NotEmpty().WithMessage("العنوان مطلوب")
            .MaximumLength(200).WithMessage("العنوان لا يمكن أن يتجاوز 200 حرف");

        RuleFor(v => v.Description)
            .NotEmpty().WithMessage("الوصف مطلوب");

        RuleFor(v => v.CaseType)
            .NotEmpty().WithMessage("نوع الحالة مطلوب");

        RuleFor(v => v.TargetAmount)
            .GreaterThan(0).When(v => v.CaseType == CaseItemType.Monetary /*|| v.CaseType == "Debt"*/)
            .WithMessage("المبلغ المستهدف يجب أن يكون أكبر من صفر.");

        // تحقق من صحة الـ JSON
        RuleFor(v => v.ExtraDetailsJson)
            .Must(BeValidJson).WithMessage("صيغة البيانات الإضافية غير صحيحة.");

        // // التحقق بناءً على النوع (استخدام الـ Property المـفكوك مباشرة)
        // الحالة الطبية: اسم المستشفى ونوع العلاج ورقم الملف ومبلغ الفاتورة،
        // ومرفق الفاتورة، والمبلغ المطلوب ما يزيدش عن مبلغ الفاتورة.
        When(v => v.CaseType == CaseItemType.HospitalityType, () =>
        {
            RuleFor(v => v.ExtraDetails)
                .Must(d => HasValue(d, CaseTypeFields.Medical.HospitalName))
                .WithMessage("الحالات الطبية يجب أن تشمل اسم المستشفى.");

            RuleFor(v => v.ExtraDetails)
                .Must(d => HasValue(d, CaseTypeFields.Medical.TreatmentType))
                .WithMessage("الحالات الطبية يجب أن تشمل نوع العلاج.");

            RuleFor(v => v.ExtraDetails)
                .Must(d => HasValue(d, CaseTypeFields.Medical.FileNumber))
                .WithMessage("الحالات الطبية يجب أن تشمل رقم الملف.");

            RuleFor(v => v.ExtraDetails)
                .Must(d => TryGetPositiveAmount(d, CaseTypeFields.Medical.InvoiceAmount, out _))
                .WithMessage("مبلغ الفاتورة أو الروشتة مطلوب ولازم يكون رقماً أكبر من صفر.");

            RuleFor(v => v.TargetAmount)
                .GreaterThan(0).WithMessage("المبلغ المطلوب للحالة الطبية لازم يكون أكبر من صفر.");

            RuleFor(v => v.TargetAmount)
                .Must((command, target) =>
                {
                    // لو المبلغ نفسه ناقص أو مش رقم، الفحص اللي فوق هو اللي بيمسكه
                    if (!TryGetPositiveAmount(command.ExtraDetails, CaseTypeFields.Medical.InvoiceAmount, out var invoice))
                        return true;

                    return target <= invoice;
                })
                .WithMessage("المبلغ المطلوب ما ينفعش يزيد عن مبلغ الفاتورة.");

            RuleFor(v => v.Attachments)
                .NotEmpty().WithMessage("مرفق الفاتورة أو الروشتة مطلوب للحالة الطبية.");
        });

        // حالة الغارمات: اسم الدائن ورقم القضية وتاريخ الاستحقاق ومبلغ السداد،
        // وإثبات السداد، والمبلغ المطلوب مطابق لمبلغ المستند.
        When(v => v.CaseType == CaseItemType.DebtType, () =>
        {
            RuleFor(v => v.ExtraDetails)
                .Must(d => HasValue(d, CaseTypeFields.Debt.CreditorName))
                .WithMessage("حالات الغارمات يجب أن تشمل اسم الدائن.");

            RuleFor(v => v.ExtraDetails)
                .Must(d => HasValue(d, CaseTypeFields.Debt.CaseNumber))
                .WithMessage("حالات الغارمات يجب أن تشمل رقم القضية أو الملف.");

            RuleFor(v => v.ExtraDetails)
                .Must(d => IsValidDate(d, CaseTypeFields.Debt.DueDate))
                .WithMessage("تاريخ الاستحقاق مطلوب ولازم يكون تاريخ صحيح (yyyy-MM-dd).");

            RuleFor(v => v.ExtraDetails)
                .Must(d => TryGetPositiveAmount(d, CaseTypeFields.Debt.SettlementAmount, out _))
                .WithMessage("مبلغ السداد مطلوب ولازم يكون رقماً أكبر من صفر.");

            RuleFor(v => v.TargetAmount)
                .GreaterThan(0).WithMessage("المبلغ المطلوب لحالة الغارمات لازم يكون أكبر من صفر.");

            RuleFor(v => v.TargetAmount)
                .Must((command, target) =>
                {
                    // لو مبلغ السداد ناقص أو مش رقم، الفحص اللي فوق هو اللي بيمسكه
                    if (!TryGetPositiveAmount(command.ExtraDetails, CaseTypeFields.Debt.SettlementAmount, out var settlement))
                        return true;

                    return target == settlement;
                })
                .WithMessage("المبلغ المطلوب لازم يكون مطابق لمبلغ السداد الموجود في المستند.");

            RuleFor(v => v.Attachments)
                .NotEmpty().WithMessage("إثبات السداد مطلوب لحالة الغارمات.");
        });
    }

    // قيمة نصية موجودة فعلاً (مش فاضية ولا مسافات)
    private static bool HasValue(Dictionary<string, string> details, string key) =>
        details.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value);

    // مبلغ كنص أكبر من صفر (بأرقام لاتينية زي ما الموبايل بيبعت)
    private static bool TryGetPositiveAmount(Dictionary<string, string> details, string key, out decimal amount)
    {
        amount = 0;

        return details.TryGetValue(key, out var raw)
               && decimal.TryParse(raw?.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out amount)
               && amount > 0;
    }

    // تاريخ صحيح بصيغة ISO (مثال: 2026-12-31)
    private static bool IsValidDate(Dictionary<string, string> details, string key)
    {
        if (!details.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
            return false;

        return DateTime.TryParse(raw.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    private bool BeValidJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return true;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return true;
        }
        catch { return false; }
    }
}