using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Cases;

namespace Tawasol.Application.Features.Cases.Commands.DeleteCase;

// حذف نهائي لأي حالة مع كل ما يتعلق بها.
public record DeleteCaseCommand(Guid CaseId) : IRequest<Result<DeleteCaseResponseDto>>;
