using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Cases.Commands.SetDefaultCaseAttachment;

/// <summary>
/// تعيين الصورة الافتراضية اللي بتظهر للحالة من برا (الكروت والقوايم).
/// صورة واحدة بس في الحالة، وبتتحط على الصور مش على ملفات الـ PDF.
/// </summary>
public record SetDefaultCaseAttachmentCommand(
    Guid CaseId,
    Guid AttachmentId,
    Guid ActorId) : IRequest<Result<bool>>;
