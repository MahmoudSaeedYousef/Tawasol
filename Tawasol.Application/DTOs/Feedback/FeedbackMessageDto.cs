using Tawasol.Domain.Entities;

namespace Tawasol.Application.DTOs.Feedback;

// رسالة «شكوى أو اقتراح» زي ما الحكيم بيشوفها في قائمته بس:
// كل حقول الرسالة وحالتها ووقتها. هاش العنوان مش هنا أبداً،
// ده تقني لحد الإرسال ومش بيظهر في أي رد.
public record FeedbackMessageDto(
    Guid Id,
    string Type,
    string Message,
    string? ContactPhone,
    string? DonationTrackingCode,
    string Status,
    DateTime CreatedAt,
    DateTime? StatusUpdatedAt,
    Guid? StatusUpdatedByUserId)
{
    public static FeedbackMessageDto From(FeedbackMessage message) => new(
        message.Id,
        message.Type.ToString(),
        message.Message,
        message.ContactPhone,
        message.DonationTrackingCode,
        message.Status.ToString(),
        message.CreatedAt,
        message.StatusUpdatedAt,
        message.StatusUpdatedByUserId);
}
