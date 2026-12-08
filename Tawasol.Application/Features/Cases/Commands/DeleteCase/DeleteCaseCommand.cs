using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Cases.Commands.DeleteCase;

// حذف نهائي لحالة مكتملة مع كل ما يتعلق بها.
public record DeleteCaseCommand(Guid CaseId) : IRequest<Result<bool>>;
