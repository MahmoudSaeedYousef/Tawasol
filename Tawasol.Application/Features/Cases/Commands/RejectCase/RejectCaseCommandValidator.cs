using FluentValidation;

namespace Tawasol.Application.Features.Cases.Commands.RejectCase;

public class RejectCaseCommandValidator : AbstractValidator<RejectCaseCommand>
{
    public RejectCaseCommandValidator()
    {
        // سبب الرفض إجباري ومفصّل: الرفض بيتبعت للمستفيد في إشعار، فلازم يقول له ليه
        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("سبب الرفض مطلوب.")
            .MinimumLength(10).WithMessage("اكتب سبب رفض أوضح (١٠ حروف على الأقل).");
    }
}
