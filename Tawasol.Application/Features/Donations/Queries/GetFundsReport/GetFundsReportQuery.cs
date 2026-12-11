using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;

namespace Tawasol.Application.Features.Donations.Queries.GetFundsReport;

// تقرير الخزاين (الحكيم بس): أرصدة منفصلة + تفصيل التبرعات بالغرض
public record GetFundsReportQuery : IRequest<Result<FundsReportDto>>;
