using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Feedback.SubmitFeedback;

// إرسال رسالة «شكوى أو اقتراح»: عام للزائر والمستخدم العادي،
// الرقم وكود متابعة التبرع اختياريين والمجهول مسموح. IpAddress
// من الطلب نفسه وبيتخزن هاشه بس لحد الإرسال، مش بيظهر في رد.
// النجاح تأكيد استلام بس: مفيش id ولا كود متابعة للرسالة.
public record SubmitFeedbackCommand(
    string? Type,
    string? Message,
    string? ContactPhone,
    string? DonationTrackingCode,
    string? IpAddress) : IRequest<Result<bool>>;
