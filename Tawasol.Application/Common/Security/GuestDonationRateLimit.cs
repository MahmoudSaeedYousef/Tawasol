namespace Tawasol.Application.Common.Security;

// حد تبرع الضيف بالساعة (٥ طلبات/ساعة) متقسم بالعنوان والجهاز مع بعض،
// مش بالعنوان لوحده: ناس كتير ورا نفس عنوان الشبكة (NAT قرية أو شركة
// اتصالات) كل جهاز فيهم ليه عدّاده، ونفس الجهاز من نفس العنوان بيتحسب
// على نفس العدّاد وبيتوقف عند الحد زي ما هو. الحد نفسه ما اتغيرش.
// معرّف الجهاز ما بيتحطش في المفتاح زي ما هو: بيتحط هاشه بس (نفس
// GuestFingerprint.ComputeDevice بتاع السقف اليومي)، فالمفتاح ثابت
// ومحدود الطول مهما كان الهيدر طويل، ومش بيكشف أي بيانات.
public static class GuestDonationRateLimit
{
    public const string GuestDonationPath = "/api/donations/guest";

    // معرّف الجهاز الحقيقي قصير (UUID من الموبايل). أي هيدر أطول من كده
    // بيتقص قبل الهاش، فالهاش نفسه شغله محدود والمفتاح طوله ثابت.
    private const int MaxDeviceIdLength = 256;

    // مفتاح التقسيم: العنوان + هاش الجهاز. لو الهيدر مش موجود أو فاضي،
    // الجهاز بيبقى "unknown" وكل الطلبات من غير جهاز من نفس العنوان
    // بتشارك عدّاد واحد (زي حد العنوان القديم بالظبط)، فمفيش تجاوز
    // للحد بمجرد حذف الهيدر، وفي نفس الوقت عدّادهم منفصل عن أي جهاز
    // حقيقي من نفس العنوان.
    public static string PartitionKey(string? ipAddress, string? deviceId)
    {
        var ip = string.IsNullOrWhiteSpace(ipAddress) ? "unknown" : ipAddress.Trim();

        if (string.IsNullOrWhiteSpace(deviceId))
            return $"ip:{ip}|device:unknown";

        var normalized = deviceId.Trim();
        if (normalized.Length > MaxDeviceIdLength)
            normalized = normalized[..MaxDeviceIdLength];

        return $"ip:{ip}|device:{GuestFingerprint.ComputeDevice(normalized)}";
    }

    // وقت الانتظار الاحتياطي لو العدّاد نفسه ما ادّاش Retry-After:
    // مسار تبرع الضيف نافذته ساعة، فلازم الاحتياطي يبقى نافذة الساعة
    // مش النافذة العامة (دقيقة)، وإلا الموبايل يعرض انتظار أقصر من
    // الحقيقي بكتير. أي مسار تاني بياخد النافذة العامة زي ما هو.
    public static int FallbackRetryAfterSeconds(
        string? path, int guestDonationWindowSeconds, int defaultWindowSeconds) =>
        string.Equals(path, GuestDonationPath, StringComparison.OrdinalIgnoreCase)
            ? guestDonationWindowSeconds
            : defaultWindowSeconds;

    // وقت انتظار السقف اليومي (١٠/٢٤ ساعة): لحد ما أقدم سجل لسه
    // محسوب في نافذة الـ٢٤ ساعة يخرج منها. لو السجل مش متاح لأي سبب
    // (اتحذف بين العدّ والقراءة مثلاً) بنرجع النافذة كلها، وده أأمن
    // من رقم صغير يخلي الضيف يحاول ويرجع يترفض.
    public static int DailyRetryAfterSeconds(DateTime? oldestInWindowCreatedAtUtc, DateTime nowUtc)
    {
        const int windowSeconds = 24 * 60 * 60;

        if (oldestInWindowCreatedAtUtc is null)
            return windowSeconds;

        var seconds = Math.Ceiling(
            (oldestInWindowCreatedAtUtc.Value.AddHours(24) - nowUtc).TotalSeconds);

        return (int)Math.Clamp(seconds, 1, windowSeconds);
    }
}
