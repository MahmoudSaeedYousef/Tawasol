using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.SetCaseUrgency;

public class SetCaseUrgencyCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork)
    : IRequestHandler<SetCaseUrgencyCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(SetCaseUrgencyCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        // مفيش تغيير فعلي: بنرجّع نجاح من غير ما نكتب حدث في السجل.
        if (@case.IsUrgent() == request.IsUrgent)
            return Result<bool>.Success(true,
                request.IsUrgent ? "الحالة مستعجلة بالفعل." : "الحالة عادية بالفعل.");

        // الأولوية بتتغير على الكيان، والـ CaseEventInterceptor بيسجّل
        // UrgencyChanged في تايم لاين الحالة لوحده.
        @case.SetUrgency(request.IsUrgent);

        await unitOfWork.SaveChangesAsync(ct);

        return Result<bool>.Success(true,
            request.IsUrgent ? "تم تحويل الحالة إلى مستعجلة." : "تم إلغاء استعجال الحالة.");
    }
}
