using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Cases;

namespace Tawasol.Application.Features.Cases.Commands.AddCaseNote;

// ملاحظة يكتبها الحكيم على الحالة، وبتتسجل في سجل الأحداث بنصها وصاحبها ووقتها.
public record AddCaseNoteCommand(
    Guid CaseId,
    string? Note) : IRequest<Result<CaseTimelineEventDto>>;
