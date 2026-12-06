// using MediatR;
// using Microsoft.AspNetCore.Http;
// using Tawasol.Application.Common.Models;
//
// namespace Tawasol.Application.Features.Cases.Commands.SubmitResearchReport;
//
// public record SubmitResearchReportCommand(
//     Guid CaseId,
//     Guid ResearcherId,
//     string FieldNotes,
//     IFormFileCollection? Photos,
//     bool IsVerified) : IRequest<Result<bool>>;
