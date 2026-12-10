using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;

namespace Tawasol.Application.Features.Cases.Commands.CloseCase;

/// <summary>
/// إقفال الحالة من شاشة الحكيم: الملاحظة بتتحفظ على الحالة، والصور بتتحفظ
/// كمرفقات للحالة بنفس مسار تخزين المرفقات.
/// </summary>
public record CloseCaseCommand(
    Guid CaseId,
    Guid ClosedBy,
    string? CompletionNote = null,
    List<FileModel>? Photos = null) : IRequest<Result<bool>>;
