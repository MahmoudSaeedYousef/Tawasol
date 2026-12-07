using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Cases.Commands.RemoveCaseAttachment;

public record RemoveCaseAttachmentCommand(Guid CaseId, Guid AttachmentId, Guid ActorId) : IRequest<Result<bool>>;
