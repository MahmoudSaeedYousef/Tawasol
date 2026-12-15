using Tawasol.Domain.Enums;

namespace Tawasol.Domain.Entities;

/// <summary>
/// سجل محاولة إرسال push واحدة من عامل الـoutbox الخلفي.
/// الإشعار المحفوظ نفسه هو صف الـoutbox (قراره وحالته عليه)،
/// وكل محاولة إرسال فعلية بتتسجل هنا بنتيجتها وسببها وميعاد
/// إعادة المحاولة لو فيه، فالتسليم قابل للقياس لكل إشعار
/// ومستخدم ونوع. مفيش توكن جهاز بيتسجل هنا أبدًا.
/// </summary>
public class NotificationDeliveryAttempt
{
    public Guid Id { get; private set; }
    public Guid NotificationId { get; private set; }
    public Guid UserId { get; private set; }
    public int AttemptNumber { get; private set; }
    public NotificationDeliveryOutcome Outcome { get; private set; }
    public string? ErrorCode { get; private set; }
    public string? ErrorMessage { get; private set; }
    public string? ProviderMessageId { get; private set; }
    public DateTime AttemptedAtUtc { get; private set; }
    public DateTime? NextRetryAtUtc { get; private set; }

    private NotificationDeliveryAttempt() { }

    public NotificationDeliveryAttempt(
        Guid notificationId,
        Guid userId,
        int attemptNumber,
        NotificationDeliveryOutcome outcome,
        DateTime attemptedAtUtc,
        string? errorCode = null,
        string? errorMessage = null,
        string? providerMessageId = null,
        DateTime? nextRetryAtUtc = null)
    {
        Id = Guid.NewGuid();
        NotificationId = notificationId;
        UserId = userId;
        AttemptNumber = attemptNumber;
        Outcome = outcome;
        AttemptedAtUtc = attemptedAtUtc;
        ErrorCode = Truncate(errorCode, 64);
        ErrorMessage = Truncate(errorMessage, 500);
        ProviderMessageId = Truncate(providerMessageId, 200);
        NextRetryAtUtc = nextRetryAtUtc;
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null
        : value.Length <= max ? value : value[..max];
}
