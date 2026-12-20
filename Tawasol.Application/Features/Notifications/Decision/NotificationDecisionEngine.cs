using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Features.Notifications.Decision;

public enum NotificationDecisionOutcome
{
    PushNow,
    Deferred,
    Grouped,
    SavedOnly,
    Cancelled
}

public static class NotificationDecisionReasons
{
    public const string Immediate = "immediate";
    public const string Critical = "critical";
    public const string QuietHours = "quiet_hours";
    public const string DailyCap = "daily_cap";
    public const string Competition = "competition";
    public const string GroupedSameTypeAndCase = "grouped_same_type_and_case";
    public const string OperationalQueue = "operational_queue";
    public const string SocialSilent = "social_silent";
    public const string Noise = "noise";
    public const string Guest = "guest";
    public const string PreferenceOff = "preference_off";
    public const string CategoryMuted = "category_muted";
    public const string SummaryMode = "summary_mode";
    public const string NoDeviceToken = "no_device_token";
    public const string AlreadySeen = "already_seen";
    public const string ExpiredOrStale = "expired_or_stale";
    public const string DuplicateSameEventOtherRole = "duplicate_same_event_other_role";
    public const string SupersededByHigherPriority = "superseded_by_higher_priority";
    public const string DueSummary = "due_summary";
    public const string Due = "due";
}

/// <summary>
/// مدخلات قرار واحد: حدث ومستلم وسياق. المحرك نقي: نفس المدخلات
/// تطلع نفس القناة والتوقيت، فالقواعد قابلة للاختبار من غير داتابيز.
/// </summary>
public sealed record NotificationDecisionInput
{
    public required string Type { get; init; }
    public required NotificationRecipientRelation Relation { get; init; }
    public required NotificationPriority Priority { get; init; }
    public Guid? CaseId { get; init; }
    public required DateTime NowUtc { get; init; }
    public DateTime? ExpiresAtUtc { get; init; }
    public bool AlreadySeen { get; init; }
    public bool IsStale { get; init; }
    public bool NotificationsEnabled { get; init; } = true;

    // تفضيلات الحساب: تصنيف الحدث وهل هو مكتوم، ساعات هدوء
    // المستخدم بتوقيت القاهرة (بداية = نهاية يعني الهدوء مقفول)،
    // وفوري ولا ملخص. الافتراضيات هي سلوك قبل التفضيلات بالظبط.
    public NotificationCategory Category { get; init; } = NotificationCategory.Personal;
    public bool CategoryEnabled { get; init; } = true;
    public int QuietStartHour { get; init; } = NotificationDecisionEngine.QuietStartHourCairo;
    public int QuietEndHour { get; init; } = NotificationDecisionEngine.QuietEndHourCairo;
    public NotificationDeliveryMode DeliveryMode { get; init; } = NotificationDeliveryMode.Instant;

    public bool HasDeviceToken { get; init; } = true;
    public bool IsExplicitFollower { get; init; }

    // سقف محمود: 10 push خارجي في اليوم بس. الصامت برا الحساب تمامًا،
    // فالعداد اللي بيأثر هو ExternalPushSentToday لوحده، وعدد الصامت
    // موجود في المدخلات عشان الاختبار يثبت إنه ما بيأثرش.
    public int ExternalPushSentToday { get; init; }
    public int SilentDeliveredToday { get; init; }

    // منافسة: فيه أهم مستني أو لسه مبعوت من قريب لنفس الشخص.
    public bool HasPendingHigherPriority { get; init; }
    public DateTime? RecentHigherPriorityPushAtUtc { get; init; }

    // تجميع: نفس النوع والحالة في نافذة قصيرة.
    public int PendingSameGroupCount { get; init; }
    public DateTime? PendingSameGroupScheduledForUtc { get; init; }
    public DateTime? RecentSameGroupPushAtUtc { get; init; }

    // طابور تشغيلي (حكيم/باحث) شامل الحدث الحالي.
    public int OperationalQueueCount { get; init; }

    // نفس الحدث وصل قبل كده لنفس الشخص بصفة تانية.
    public NotificationPriority? ExistingSameEventPriority { get; init; }
    public NotificationRecipientRelation? ExistingSameEventRelation { get; init; }
    public bool ExistingSameEventPushSent { get; init; }

    // عند الاستحقاق في الموزّع: عدد اللي هيتغطوا بملخص واحد،
    // وهل فيه أهم كسب نفس الدقيقة.
    public int GroupCount { get; init; } = 1;
    public bool CompetingHigherPriorityDue { get; init; }
}

public sealed record NotificationDecision(
    NotificationDecisionOutcome Outcome,
    string Reason,
    DateTime? ScheduledForUtc,
    string GroupKey,
    bool SupersedeExistingSameEvent = false);

public static class NotificationDecisionEngine
{
    // قرارات محمود الثابتة.
    public const int DailyExternalPushCap = 10;
    public const int QuietStartHourCairo = 0;
    public const int QuietEndHourCairo = 8;

    public static readonly TimeSpan GroupWindow = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan CompetitionWindow = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan OperationalGroupDelay = TimeSpan.FromMinutes(30);

    // ملخص مرتين في اليوم بتوقيت القاهرة: الصبح بعد الهدوء
    // الافتراضي، وبالليل قبل ما اليوم يقفل.
    public static readonly int[] SummaryHoursCairo = { 9, 20 };
    public const int OperationalQueueThreshold = 3;

    private static readonly Lazy<TimeZoneInfo> Cairo = new(() =>
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("Egypt Standard Time"); }
    });

    public static string GroupKeyFor(string type, Guid? caseId) =>
        $"{type}:{(caseId.HasValue ? caseId.Value.ToString() : "-")}";

    // خريطة الأحداث الحالية لأولوية افتراضية حسب علاقة المستلم.
    // التذكير الأخير حرج لأنه إجراء بميعاد قرب يخلص، والأول شخصي.
    public static NotificationPriority DefaultPriority(
        string type, NotificationRecipientRelation relation, bool isFinalReminder = false) =>
        type switch
        {
            PushNotificationData.PledgeReminder or PushNotificationData.DonationReminder
                => isFinalReminder ? NotificationPriority.Critical : NotificationPriority.Personal,
            PushNotificationData.CasePublished
                => relation == NotificationRecipientRelation.CaseOwner
                    ? NotificationPriority.Personal
                    : NotificationPriority.Operational,
            PushNotificationData.DonationVerified or PushNotificationData.PledgeAccepted
                or PushNotificationData.PledgeRejected or PushNotificationData.PledgeCancelled
                or PushNotificationData.DeliveryConfirmed
                or PushNotificationData.CaseRejected or PushNotificationData.PledgeExpired
                or PushNotificationData.DonationExpired or PushNotificationData.DonationRejected
                or PushNotificationData.IdentityApproved or PushNotificationData.IdentityRejected
                => NotificationPriority.Personal,
            PushNotificationData.ReviewQueueHakim or PushNotificationData.ReviewQueueResearcher
                => NotificationPriority.Operational,
            _ => NotificationPriority.Social
        };

    public static NotificationDecision Decide(NotificationDecisionInput input)
    {
        var groupKey = GroupKeyFor(input.Type, input.CaseId);
        var now = AsUtc(input.NowUtc);

        NotificationDecision Make(NotificationDecisionOutcome outcome, string reason,
            DateTime? scheduled = null, bool supersede = false) =>
            new(outcome, reason, scheduled, groupKey, supersede);

        // إلغاء القديم والمنتهي والمتشاف قبل أي حاجة.
        if (input.AlreadySeen)
            return Make(NotificationDecisionOutcome.Cancelled, NotificationDecisionReasons.AlreadySeen);
        if (input.IsStale || (input.ExpiresAtUtc.HasValue && AsUtc(input.ExpiresAtUtc.Value) <= now))
            return Make(NotificationDecisionOutcome.Cancelled, NotificationDecisionReasons.ExpiredOrStale);

        // منع التكرار عبر الصفات: نفس الحدث لنفس الشخص بصفة تانية.
        // اللي وصل push خلاص أو أولويته أعلى أو مساوية يكسب، والجديد
        // يتلغي. لو القديم كان صامت بس والجديد أعلى، الجديد يكمل
        // والقديم يتشال من البادج (Supersede) فيوصل واحد بس.
        var supersedeExisting = false;
        if (input.ExistingSameEventPriority.HasValue
            && input.ExistingSameEventRelation.HasValue
            && input.ExistingSameEventRelation.Value != input.Relation)
        {
            if (input.ExistingSameEventPushSent
                || input.ExistingSameEventPriority.Value >= input.Priority)
                return Make(NotificationDecisionOutcome.Cancelled,
                    NotificationDecisionReasons.DuplicateSameEventOtherRole);
            supersedeExisting = true;
        }

        if (input.Relation == NotificationRecipientRelation.Guest)
            return Make(NotificationDecisionOutcome.SavedOnly, NotificationDecisionReasons.Guest, supersede: supersedeExisting);
        if (!input.NotificationsEnabled)
            return Make(NotificationDecisionOutcome.SavedOnly, NotificationDecisionReasons.PreferenceOff, supersede: supersedeExisting);

        // تصنيف مكتوم: محفوظ وبادج بس. الحرج مستثنى حتى لو وصل
        // مكتوم من أي متصل: ما بيُكتمش إلا بالسويتش العام فوق.
        if (!input.CategoryEnabled && input.Category != NotificationCategory.Critical)
            return Make(NotificationDecisionOutcome.SavedOnly, NotificationDecisionReasons.CategoryMuted, supersede: supersedeExisting);

        if (!input.HasDeviceToken)
            return Make(NotificationDecisionOutcome.SavedOnly, NotificationDecisionReasons.NoDeviceToken, supersede: supersedeExisting);

        // الحرج بس يكسر الهدوء والسقف والمنافسة والتجميع والملخص.
        if (input.Priority == NotificationPriority.Critical)
            return Make(NotificationDecisionOutcome.PushNow, NotificationDecisionReasons.Critical, supersede: supersedeExisting);

        if (input.Priority == NotificationPriority.Noise)
            return Make(NotificationDecisionOutcome.SavedOnly, NotificationDecisionReasons.Noise, supersede: supersedeExisting);

        // منافسة: الأهم مستني أو لسه واصل، فالأقل (تشغيلي/اجتماعي)
        // ينزل محفوظ وبادج. الشخصي ما بيخسرش قدام حد غير التجميع.
        var competing = input.HasPendingHigherPriority
            || (input.RecentHigherPriorityPushAtUtc.HasValue
                && now - AsUtc(input.RecentHigherPriorityPushAtUtc.Value) < CompetitionWindow);
        if (competing && input.Priority <= NotificationPriority.Operational)
            return Make(NotificationDecisionOutcome.SavedOnly, NotificationDecisionReasons.Competition, supersede: supersedeExisting);

        // وضع الملخص: الشخصي والتذكيرات والعامة للمتابع الصريح
        // يستنوا ميعاد الملخص الجاي ويوصلوا مجمعين، إلا لو
        // صلاحيتهم بتخلص قبل الملخص: تذكير ميعاده بيعدي ما
        // يستناش ملخص يوصل بعد فواته. طوابير المراجعة مجمعة
        // أصلًا بقواعدها، والاجتماعي لغير المتابع بيضل صامت.
        if (input.DeliveryMode == NotificationDeliveryMode.Summary
            && input.Category != NotificationCategory.ReviewQueue
            && (input.Priority >= NotificationPriority.Personal
                || (input.Priority == NotificationPriority.Social
                    && input.IsExplicitFollower)))
        {
            var summaryAt = NextSummaryUtc(now, input.QuietStartHour, input.QuietEndHour);
            if (!input.ExpiresAtUtc.HasValue || AsUtc(input.ExpiresAtUtc.Value) > summaryAt)
                return Make(NotificationDecisionOutcome.Grouped, NotificationDecisionReasons.SummaryMode,
                    summaryAt, supersedeExisting);
        }

        // سقف الـ10 على الـpush الخارجي بس: الصامت ما بيتحسبش هنا.
        if (input.ExternalPushSentToday >= DailyExternalPushCap)
            return Make(NotificationDecisionOutcome.SavedOnly, NotificationDecisionReasons.DailyCap, supersede: supersedeExisting);

        if (input.Priority == NotificationPriority.Social)
        {
            if (!input.IsExplicitFollower)
                return Make(NotificationDecisionOutcome.SavedOnly, NotificationDecisionReasons.SocialSilent, supersede: supersedeExisting);
            return Make(NotificationDecisionOutcome.Grouped, NotificationDecisionReasons.GroupedSameTypeAndCase,
                AdjustForQuiet(now + GroupWindow, input.QuietStartHour, input.QuietEndHour), supersedeExisting);
        }

        // تشغيلي للدور: محفوظ وبادج، وpush مجمع لو الطابور كبر
        // أو عدى وقت التجميع من غير ما يتشاف.
        if (input.Priority == NotificationPriority.Operational)
        {
            var due = input.OperationalQueueCount >= OperationalQueueThreshold
                ? now.AddMinutes(1)
                : now + OperationalGroupDelay;
            return Make(NotificationDecisionOutcome.Grouped, NotificationDecisionReasons.OperationalQueue,
                AdjustForQuiet(due, input.QuietStartHour, input.QuietEndHour), supersedeExisting);
        }

        // تجميع نفس النوع والحالة في نافذة قصيرة بدل push لكل واحد.
        // إلا لو النسخة دي بتستبدل صامتة بصفة أقل لنفس الحدث:
        // الأعلى أولوية يوصل فورًا والصامت يتشال، مش يتجمع معاه.
        if (!supersedeExisting && input.PendingSameGroupCount > 0)
            return Make(NotificationDecisionOutcome.Grouped, NotificationDecisionReasons.GroupedSameTypeAndCase,
                AdjustForQuiet(input.PendingSameGroupScheduledForUtc.HasValue
                    ? AsUtc(input.PendingSameGroupScheduledForUtc.Value)
                    : now + GroupWindow, input.QuietStartHour, input.QuietEndHour), supersedeExisting);
        if (!supersedeExisting && input.RecentSameGroupPushAtUtc.HasValue
            && now - AsUtc(input.RecentSameGroupPushAtUtc.Value) < GroupWindow)
            return Make(NotificationDecisionOutcome.Grouped, NotificationDecisionReasons.GroupedSameTypeAndCase,
                AdjustForQuiet(AsUtc(input.RecentSameGroupPushAtUtc.Value) + GroupWindow, input.QuietStartHour, input.QuietEndHour), supersedeExisting);

        // هدوء المستخدم (الافتراضي 00:00-08:00 القاهرة): غير
        // الحرج يستنى لنهاية الهدوء.
        if (IsQuiet(now, input.QuietStartHour, input.QuietEndHour))
            return Make(NotificationDecisionOutcome.Deferred, NotificationDecisionReasons.QuietHours,
                QuietEndUtc(now, input.QuietStartHour, input.QuietEndHour), supersedeExisting);

        return Make(NotificationDecisionOutcome.PushNow, NotificationDecisionReasons.Immediate, supersede: supersedeExisting);
    }

    // قرار تاني عند الاستحقاق في الموزّع: اللي اتأجل أو اتجمع
    // بيتراجع بنفس القواعد قبل ما يطلع push فعلي.
    public static NotificationDecision DecideDispatch(NotificationDecisionInput input)
    {
        var groupKey = GroupKeyFor(input.Type, input.CaseId);
        var now = AsUtc(input.NowUtc);

        NotificationDecision Make(NotificationDecisionOutcome outcome, string reason, DateTime? scheduled = null) =>
            new(outcome, reason, scheduled, groupKey);

        if (input.AlreadySeen)
            return Make(NotificationDecisionOutcome.Cancelled, NotificationDecisionReasons.AlreadySeen);
        if (input.IsStale || (input.ExpiresAtUtc.HasValue && AsUtc(input.ExpiresAtUtc.Value) <= now))
            return Make(NotificationDecisionOutcome.Cancelled, NotificationDecisionReasons.ExpiredOrStale);
        if (input.Relation == NotificationRecipientRelation.Guest)
            return Make(NotificationDecisionOutcome.SavedOnly, NotificationDecisionReasons.Guest);
        if (!input.NotificationsEnabled)
            return Make(NotificationDecisionOutcome.SavedOnly, NotificationDecisionReasons.PreferenceOff);
        // الكتم اتفعّل بعد الجدولة: الموزّع بيحترمه عند الاستحقاق
        // بدل ما يبعت وعد المستخدم كسره بنفسه.
        if (!input.CategoryEnabled && input.Category != NotificationCategory.Critical)
            return Make(NotificationDecisionOutcome.SavedOnly, NotificationDecisionReasons.CategoryMuted);
        if (!input.HasDeviceToken)
            return Make(NotificationDecisionOutcome.SavedOnly, NotificationDecisionReasons.NoDeviceToken);
        if (input.Priority == NotificationPriority.Critical)
            return Make(NotificationDecisionOutcome.PushNow, NotificationDecisionReasons.Critical);
        if (input.Priority == NotificationPriority.Noise)
            return Make(NotificationDecisionOutcome.SavedOnly, NotificationDecisionReasons.Noise);

        // أهم كسب نفس الدقيقة: الخاسر يستنى شوية بدل ما يزحم،
        // والملخص الواحد بيتحسب push خارجي واحد في السقف.
        if (input.CompetingHigherPriorityDue)
            return Make(NotificationDecisionOutcome.Deferred, NotificationDecisionReasons.Competition,
                AdjustForQuiet(now + CompetitionWindow, input.QuietStartHour, input.QuietEndHour));
        if (input.ExternalPushSentToday >= DailyExternalPushCap)
            return Make(NotificationDecisionOutcome.SavedOnly, NotificationDecisionReasons.DailyCap);
        if (IsQuiet(now, input.QuietStartHour, input.QuietEndHour))
            return Make(NotificationDecisionOutcome.Deferred, NotificationDecisionReasons.QuietHours,
                QuietEndUtc(now, input.QuietStartHour, input.QuietEndHour));

        return Make(NotificationDecisionOutcome.PushNow,
            input.GroupCount > 1 ? NotificationDecisionReasons.DueSummary : NotificationDecisionReasons.Due);
    }

    public static bool IsQuiet(DateTime nowUtc) =>
        IsQuiet(nowUtc, QuietStartHourCairo, QuietEndHourCairo);

    // هدوء المستخدم: ممكن يعدي نص الليل (22 ل7) أو يبقى جوه
    // اليوم (13 ل15)، وبداية = نهاية معناها مقفول خالص.
    public static bool IsQuiet(DateTime nowUtc, int quietStartHour, int quietEndHour)
    {
        if (quietStartHour == quietEndHour) return false;
        var hour = TimeZoneInfo.ConvertTimeFromUtc(AsUtc(nowUtc), Cairo.Value).Hour;
        return quietStartHour < quietEndHour
            ? hour >= quietStartHour && hour < quietEndHour
            : hour >= quietStartHour || hour < quietEndHour;
    }

    public static DateTime QuietEndUtc(DateTime nowUtc) =>
        QuietEndUtc(nowUtc, QuietStartHourCairo, QuietEndHourCairo);

    // نهاية الهدوء اللي اللحظة دي جواه، بتوقيت القاهرة.
    public static DateTime QuietEndUtc(DateTime nowUtc, int quietStartHour, int quietEndHour)
    {
        var cairo = TimeZoneInfo.ConvertTimeFromUtc(AsUtc(nowUtc), Cairo.Value);
        var endCairo = cairo.Date.AddHours(quietEndHour);
        // هدوء بيعدي نص الليل ولسه في جزئه اللي قبل نص الليل:
        // النهاية بكرة الصبح مش النهاردة.
        if (quietStartHour > quietEndHour && cairo.Hour >= quietStartHour)
            endCairo = endCairo.AddDays(1);
        else if (quietStartHour < quietEndHour && cairo.Hour >= quietEndHour)
            endCairo = endCairo.AddDays(1);
        return TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(endCairo, DateTimeKind.Unspecified), Cairo.Value);
    }

    public static DateTime AdjustForQuiet(DateTime whenUtc) =>
        AdjustForQuiet(whenUtc, QuietStartHourCairo, QuietEndHourCairo);

    public static DateTime AdjustForQuiet(DateTime whenUtc, int quietStartHour, int quietEndHour)
    {
        var when = AsUtc(whenUtc);
        return IsQuiet(when, quietStartHour, quietEndHour)
            ? QuietEndUtc(when, quietStartHour, quietEndHour)
            : when;
    }

    // ميعاد الملخص الجاي (9 أو 20 قاهرة) بعد اللحظة دي، ولو
    // الميعاد جوه هدوء المستخدم بيتحرك لنهاية الهدوء.
    public static DateTime NextSummaryUtc(DateTime nowUtc, int quietStartHour, int quietEndHour)
    {
        var cairo = TimeZoneInfo.ConvertTimeFromUtc(AsUtc(nowUtc), Cairo.Value);
        foreach (var hour in SummaryHoursCairo)
        {
            var slotCairo = cairo.Date.AddHours(hour);
            if (slotCairo > cairo)
                return AdjustForQuiet(
                    TimeZoneInfo.ConvertTimeToUtc(
                        DateTime.SpecifyKind(slotCairo, DateTimeKind.Unspecified), Cairo.Value),
                    quietStartHour, quietEndHour);
        }
        var tomorrowCairo = cairo.Date.AddDays(1).AddHours(SummaryHoursCairo[0]);
        return AdjustForQuiet(
            TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(tomorrowCairo, DateTimeKind.Unspecified), Cairo.Value),
            quietStartHour, quietEndHour);
    }

    // حدود يوم القاهرة بـUTC، عشان سقف الـ10 يتصفر مع يوم المستخدم.
    public static (DateTime StartUtc, DateTime EndUtc) CairoDayBoundsUtc(DateTime nowUtc)
    {
        var cairo = TimeZoneInfo.ConvertTimeFromUtc(AsUtc(nowUtc), Cairo.Value);
        var start = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(cairo.Date, DateTimeKind.Unspecified), Cairo.Value);
        var end = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(cairo.Date.AddDays(1), DateTimeKind.Unspecified), Cairo.Value);
        return (start, end);
    }

    private static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
