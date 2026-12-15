using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;

namespace Tawasol.Application.Features.Donations.Queries.GetAdminDonations;

/// <summary>
/// قائمة تبرعات الحكيم الشاملة. Status وPurpose أسماء enum زي ما هي
/// (Pending / Verified / Rejected، وأغراض التبرع الستة) وأي قيمة تانية
/// بتترفض. GeneralOnly بيقصر القائمة على التبرعات العامة من غير حالة،
/// وSearch بيدوّر في الكود المرجعي أو اسم المتبرع.
/// </summary>
public record GetAdminDonationsQuery(
    Guid RequesterId,
    string? Status = null,
    string? Purpose = null,
    bool GeneralOnly = false,
    string? Search = null,
    int Page = 1,
    int PageSize = 20) : IRequest<Result<AdminDonationsDto>>;
