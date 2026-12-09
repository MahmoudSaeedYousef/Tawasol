using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;

namespace Tawasol.Application.Features.Cases.Commands.ReplaceCaseAttachmentImage;

/// <summary>
/// استبدال صورة حالة بالنسخة المطموسة. بيرجع رابط الصورة الجديد.
/// الحكيم بس اللي بيستخدمها (الصلاحية متظبطة على الـ endpoint).
/// </summary>
public record ReplaceCaseAttachmentImageCommand(
    Guid CaseId,
    Guid AttachmentId,
    FileModel File,
    Guid ActorId) : IRequest<Result<string>>;
