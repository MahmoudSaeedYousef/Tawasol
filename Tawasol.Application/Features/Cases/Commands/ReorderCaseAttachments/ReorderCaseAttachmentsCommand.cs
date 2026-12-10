using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Cases.Commands.ReorderCaseAttachments;

/// <summary>
/// ترتيب صور الحالة بالترتيب اللي الحكيم عايزه.
/// القايمة لازم تكون كل صور الحالة مرة واحدة بالظبط، بالترتيب المطلوب.
/// </summary>
public record ReorderCaseAttachmentsCommand(
    Guid CaseId,
    List<Guid> AttachmentIds,
    Guid ActorId) : IRequest<Result<bool>>;
