using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;

namespace Tawasol.Application.Features.Donations.Queries.GetAdminPledges;

/// <summary>
/// قائمة تعهدات الحكيم الشاملة: كل التعهدات العينية بحالاتها، الأحدث
/// أولاً. Status اختياري واسم حالة زي ما هو في الـ enum (Pending /
/// Verified / Delivered / Rejected / Cancelled) وأي قيمة تانية بتترفض،
/// ومن غيره القائمة بترجع الكل.
/// </summary>
public record GetAdminPledgesQuery(
    Guid RequesterId,
    string? Status = null) : IRequest<Result<List<AdminPledgeDto>>>;
