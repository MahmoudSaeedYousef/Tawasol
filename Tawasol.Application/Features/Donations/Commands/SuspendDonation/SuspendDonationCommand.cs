using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Donations.Commands.SuspendDonation;

// تعليق عملية الدفع من الحكيم لنقص مرفقات (خيار ثالث غير الموافقة
// والرفض، قرار محمود 2026-12-19): سبب/ناقص مكتوب إلزامي، والمبلغ
// يفضل محجوز، ومهلة إكمال 72 ساعة وبعدها يرجع للحكيم.
public record SuspendDonationCommand(Guid DonationId, string? Reason)
    : IRequest<Result<bool>>;
