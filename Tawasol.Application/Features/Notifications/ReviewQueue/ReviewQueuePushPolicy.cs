namespace Tawasol.Application.Features.Notifications.ReviewQueue;

/// <summary>
/// لقطة طابور مراجعة واحد (حكيم أو باحث): أعداد عددية لكل فئة وأقدم عنصر
/// مستني. الصيغة العددية مقصودة: الإشعار المجمّع بيقول «كام» مش «مين»،
/// فمفيش اسم ولا مبلغ ولا سبب بيطلع على شاشة القفل.
/// </summary>
public sealed record ReviewQueueSnapshot(
    IReadOnlyList<(string Label, int Count)> Categories,
    DateTime? OldestPendingAtUtc)
{
    public int Total => Categories.Sum(c => c.Count);

    public static ReviewQueueSnapshot Empty { get; } =
        new(Array.Empty<(string, int)>(), null);

    /// <summary>نص عددي واحد: «٣ تبرعات مستنية مراجعتك، وحالتين...» بأرقام صريحة.</summary>
    public string ToNumericMessage()
    {
        var parts = Categories
            .Where(c => c.Count > 0)
            .Select(c => $"{c.Count} {c.Label}")
            .ToList();

        return parts.Count == 0
            ? "مفيش حاجة مستنية مراجعتك دلوقتي."
            : "مستني مراجعتك: " + string.Join("، ", parts) + ".";
    }
}

/// <summary>
/// قواعد الـpush المجمّع لطوابير المراجعة (تشغيلية للدور، مش حرجة):
/// الإشعار المحفوظ والبادج بيوصلوا فورًا، والـpush الخارجي بيستنى حد
/// طابور أو وقت، وبيحترم سقف اليوم وساعات الهدوء. السقف للـpush
/// الخارجي اللي بيصحّي الموبايل بس؛ الصامت (محفوظ وبادج وSignalR)
/// برّه الحساب خالص وما بيستهلكش من العشرة. دي قواعد الطابور بس؛ السقف
/// والهدوء على مستوى كل إشعارات المستخدم مسؤولية محرك القرار (مجموعة 1)،
/// ولما يوصل بيحل محل الفحص المحلي هنا من غير ما تتغير تغطية الأحداث.
/// </summary>
public static class ReviewQueuePushPolicy
{
    /// <summary>الطابور وصل الحد ده: push مجمّع واحد بدل push لكل عنصر.</summary>
    public const int QueueThreshold = 5;

    /// <summary>أقدم عنصر عدى عليه الوقت ده من غير مراجعة: push حتى لو العدد صغير.</summary>
    public static readonly TimeSpan OldestAgeThreshold = TimeSpan.FromHours(4);

    /// <summary>سقف الـpush الخارجي للطابور في اليوم لكل مستخدم (غير الحرج). الصامت برّه الحساب.</summary>
    public const int DailyPushCap = 10;

    /// <summary>أقل فاصل بين pushين مجمّعين لنفس الطابور، إلا لو الطابور كبر فجأة.</summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromHours(4);

    /// <summary>نمو الطابور بالقدر ده بعد آخر push بيكسر الـcooldown.</summary>
    public const int SurgeGrowth = 5;

    // ساعات الهدوء بتوقيت القاهرة: من نص الليل لثمانية الصبح.
    public const int QuietStartHourCairo = 0;
    public const int QuietEndHourCairo = 8;

    private static readonly TimeZoneInfo CairoTimeZone = LoadCairoTimeZone();

    private static TimeZoneInfo LoadCairoTimeZone()
    {
        // اسم IANA على لينكس واسم ويندوز على ويندوز؛ الاتنين لنفس المنطقة.
        foreach (var id in new[] { "Africa/Cairo", "Egypt Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }

        return TimeZoneInfo.Utc;
    }

    public static DateTime ToCairo(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), CairoTimeZone);

    public static bool IsQuietHours(DateTime nowUtc) =>
        IsQuietHours(nowUtc, QuietStartHourCairo, QuietEndHourCairo);

    // هدوء المستخدم نفسه: ممكن يعدي نص الليل، وبداية = نهاية
    // معناها الهدوء مقفول. نفس قاعدة محرك القرار بالظبط.
    public static bool IsQuietHours(DateTime nowUtc, int quietStartHour, int quietEndHour)
    {
        if (quietStartHour == quietEndHour) return false;
        var hour = ToCairo(nowUtc).Hour;
        return quietStartHour < quietEndHour
            ? hour >= quietStartHour && hour < quietEndHour
            : hour >= quietStartHour || hour < quietEndHour;
    }

    /// <summary>يوم القاهرة اللي بيتحسب عليه سقف الـpush.</summary>
    public static DateOnly CairoDay(DateTime nowUtc) => DateOnly.FromDateTime(ToCairo(nowUtc));

    /// <summary>
    /// هل الـpush المجمّع مستحق دلوقتي؟ المحفوظ والبادج مش داخلين هنا:
    /// دول بيوصلوا فورًا دايمًا، والقرار ده للتنبيه اللي بيصحّي الموبايل بس.
    /// </summary>
    public static bool ShouldPush(
        ReviewQueueSnapshot snapshot,
        DateTime nowUtc,
        DateTime? lastPushAtUtc,
        int lastPushedTotal,
        int pushesToday) =>
        ShouldPush(snapshot, nowUtc, lastPushAtUtc, lastPushedTotal, pushesToday,
            QuietStartHourCairo, QuietEndHourCairo, categoryEnabled: true);

    // نسخة بتفضيلات الحساب: تصنيف طوابير المراجعة المكتوم وهدوء
    // المستخدم بيوقفوا الـpush، والمحفوظ والبادج بيضلوا فوريين.
    public static bool ShouldPush(
        ReviewQueueSnapshot snapshot,
        DateTime nowUtc,
        DateTime? lastPushAtUtc,
        int lastPushedTotal,
        int pushesToday,
        int quietStartHour,
        int quietEndHour,
        bool categoryEnabled)
    {
        if (!categoryEnabled) return false;
        if (snapshot.Total <= 0) return false;
        if (IsQuietHours(nowUtc, quietStartHour, quietEndHour)) return false;
        if (pushesToday >= DailyPushCap) return false;

        var reachedThreshold = snapshot.Total >= QueueThreshold;
        var oldestTooOld = snapshot.OldestPendingAtUtc.HasValue
            && nowUtc - snapshot.OldestPendingAtUtc.Value >= OldestAgeThreshold;
        if (!reachedThreshold && !oldestTooOld) return false;

        if (lastPushAtUtc.HasValue && nowUtc - lastPushAtUtc.Value < Cooldown)
        {
            // جوه الـcooldown: موجة جديدة كبيرة بس اللي تستاهل تنبيه تاني.
            return snapshot.Total >= lastPushedTotal + SurgeGrowth;
        }

        return true;
    }
}
