using Tawasol.Domain.Enums;

namespace Tawasol.Application.Common.Feedback;

// قيم «شكوى أو اقتراح» في العقد مع العملاء وحدودها ضد الإزعاج.
// التحليل بالأسماء المعروفة بس: رقم أو قيمة غريبة بتترفض بدل ما
// تتسجل نوع/حالة ما حدش اختارهم (Enum.TryParse بيقبل الأرقام).
public static class FeedbackValues
{
    // نفس العنوان: 5 رسائل في 24 ساعة. نفس رقم التواصل (لو اتبعت):
    // 5 رسائل في 30 يوم، عشان الرقم الحقيقي ما يبقاش قناة إزعاج
    // والشكوى الحقيقية ما تتقفلش بسرعة.
    public const int MaxPerIpPerDay = 5;
    public const int MaxPerPhonePer30Days = 5;

    public static bool TryParseType(string? value, out FeedbackMessageType type)
    {
        switch (value?.Trim())
        {
            case var v when string.Equals(v, nameof(FeedbackMessageType.DonationProblem), StringComparison.OrdinalIgnoreCase):
                type = FeedbackMessageType.DonationProblem;
                return true;
            case var v when string.Equals(v, nameof(FeedbackMessageType.CaseNote), StringComparison.OrdinalIgnoreCase):
                type = FeedbackMessageType.CaseNote;
                return true;
            case var v when string.Equals(v, nameof(FeedbackMessageType.Suggestion), StringComparison.OrdinalIgnoreCase):
                type = FeedbackMessageType.Suggestion;
                return true;
            case var v when string.Equals(v, nameof(FeedbackMessageType.Other), StringComparison.OrdinalIgnoreCase):
                type = FeedbackMessageType.Other;
                return true;
            default:
                type = default;
                return false;
        }
    }

    public static bool TryParseStatus(string? value, out FeedbackMessageStatus status)
    {
        switch (value?.Trim())
        {
            case var v when string.Equals(v, nameof(FeedbackMessageStatus.New), StringComparison.OrdinalIgnoreCase):
                status = FeedbackMessageStatus.New;
                return true;
            case var v when string.Equals(v, nameof(FeedbackMessageStatus.Seen), StringComparison.OrdinalIgnoreCase):
                status = FeedbackMessageStatus.Seen;
                return true;
            case var v when string.Equals(v, nameof(FeedbackMessageStatus.Done), StringComparison.OrdinalIgnoreCase):
                status = FeedbackMessageStatus.Done;
                return true;
            default:
                status = default;
                return false;
        }
    }

    // وقت الانتظار الحقيقي لحد الإزعاج: لحد ما الرسالة اللي
    // خروجها من النافذة بيفتح مكان تعدّي النافذة. لو مش متاحة
    // لأي سبب بنرجع النافذة كلها، أأمن من رقم صغير يخلي
    // المحاولة الجاية تترفض تاني (نفس منطق سقف تبرع الضيف).
    public static int RetryAfterSeconds(
        DateTime? relevantCreatedAtUtc, DateTime nowUtc, TimeSpan window)
    {
        if (relevantCreatedAtUtc is null)
            return (int)window.TotalSeconds;

        var seconds = Math.Ceiling(
            (relevantCreatedAtUtc.Value.Add(window) - nowUtc).TotalSeconds);
        return (int)Math.Clamp(seconds, 1, window.TotalSeconds);
    }
}
