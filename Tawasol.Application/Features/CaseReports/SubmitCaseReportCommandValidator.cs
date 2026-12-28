using FluentValidation;
using Tawasol.Domain.Entities;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Application.Features.CaseReports;

// تحقق فورم البلاغ: كل رفض هنا بيطلع 400 برسالة عربية من
// ValidationBehavior. الرقم موبايل مصري بصيغته الموحدة زي باقي
// المشروع (PhoneNumber)، والموافقة إلزامية.
public class SubmitCaseReportCommandValidator : AbstractValidator<SubmitCaseReportCommand>
{
    public SubmitCaseReportCommandValidator()
    {
        RuleFor(v => v.FamilyName)
            .Must(v => v is not null && v.Trim().Length is >= 2 and <= CaseReport.MaxFamilyNameLength)
            .WithMessage("اكتب اسم الأسرة أو الشخص (من حرفين لـ200 حرف).");

        RuleFor(v => v.ContactPhone)
            .Must(v => PhoneNumber.IsEgyptianMobile(PhoneNumber.Normalize(v)))
            .WithMessage("اكتب رقم موبايل مصري صحيح للتواصل.");

        RuleFor(v => v.Area)
            .Must(v => v is not null && v.Trim().Length is >= 2 and <= CaseReport.MaxAreaLength)
            .WithMessage("اكتب العنوان أو المنطقة (من حرفين لـ200 حرف).");

        RuleFor(v => v.NeedSummary)
            .Must(v => v is not null && v.Trim().Length is >= 3 and <= CaseReport.MaxNeedSummaryLength)
            .WithMessage("اكتب باختصار إيه اللي محتاجينه (من 3 لـ1000 حرف).");

        // موافقة الأسرة على التواصل إلزامية: من غيرها مفيش بلاغ
        RuleFor(v => v.FamilyConsent)
            .Equal(true)
            .WithMessage("لازم تأكد إن الأسرة موافقة إننا نتواصل معاها.");
    }
}
