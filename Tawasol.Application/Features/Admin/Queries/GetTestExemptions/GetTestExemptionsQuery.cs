using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Admin;

namespace Tawasol.Application.Features.Admin.Queries.GetTestExemptions;

// قائمة استثناءات التجربة المعتمدة (الحكيم بس).
public record GetTestExemptionsQuery(bool IsHakim)
    : IRequest<Result<List<TestExemptionDto>>>;
