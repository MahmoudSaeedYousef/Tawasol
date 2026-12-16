using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Features.Cases.Commands.SetCaseAttachmentKind;

// إعادة تصنيف مرفق حالة (الحكيم بس): صورة عرض أو مستند إثبات.
// بيصلح تصنيف المرفقات القديمة اللي اتصنفت بالحذر في الـmigration.
public record SetCaseAttachmentKindCommand(
    Guid CaseId,
    Guid AttachmentId,
    CaseAttachmentKind Kind,
    Guid ActorId) : IRequest<Result<bool>>;
