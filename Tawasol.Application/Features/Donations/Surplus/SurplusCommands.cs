using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;

namespace Tawasol.Application.Features.Donations.Surplus;

// حسم الفائض بموافقة المتبرع: تحويله لحالة تانية مشابهة أو طلب
// استرداده. صاحب الفائض المسجل بيتعرف من التوكن، والضيف بكود
// الدفع (نفس نموذج متابعة التبرع ورفع الإيصال بالكود)، والحكيم
// يقدر ينفذ بموافقة المتبرع اللي وصلته بره التطبيق.
public record RedirectSurplusDonationCommand(
    Guid? DonationId,
    string? PaymentCode,
    Guid TargetCaseId,
    Guid? DonorId = null,
    bool IsHakim = false,
    string? GuestDeviceHash = null)
    : IRequest<Result<SurplusResolutionDto>>;

public record RequestSurplusRefundCommand(
    Guid? DonationId,
    string? PaymentCode,
    Guid? DonorId = null,
    bool IsHakim = false)
    : IRequest<Result<SurplusResolutionDto>>;

// الحكيم أكّد إن مبلغ الفائض رجع للمتبرع بره التطبيق (مفيش دفع
// إلكتروني جوه واصل): السجل بيقفل وبيخرج من طابور المراجعة.
public record MarkSurplusRefundedCommand(Guid DonationId)
    : IRequest<Result<SurplusResolutionDto>>;
