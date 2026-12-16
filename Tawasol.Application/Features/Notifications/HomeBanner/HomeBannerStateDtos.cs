using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Features.Notifications.HomeBanner;

// عقد مزامنة بانر الرئيسية مع الموبايل. الحالة بتتسافر باسمها
// (seen/dismissed/snoozed/cleared) مش برقم، عشان العقد يفضل مقروء
// ولو ترتيب الـenum اتغير في الباك ما يكسرش موبايل قديم.
public record HomeBannerStateEntryDto(
    string EventKey,
    string Kind,
    DateTime? SnoozedUntilUtc,
    DateTime UpdatedAtUtc);

public record HomeBannerStateSnapshotDto(List<HomeBannerStateEntryDto> Entries);

// دفعة مزامنة من جهاز واحد. Migration يعني دي حالة محلية قديمة
// بتترفع أول مرة: بتملأ الفراغات بس وما تمسش قرار موجود على
// الحساب من جهاز تاني، عشان جهاز لسه بيحدّث ما يمسحش الأحدث.
public record SyncHomeBannerStateRequest(
    List<HomeBannerStateEntryDto>? Entries,
    bool Migration = false);

public static class HomeBannerStateMapping
{
    public const int MaxEventKeyLength = 200;
    public const int MaxEntriesPerSync = 300;

    // سقف حالات الحساب: الموبايل بيحتفظ بـ200 «اتشاف» و200 إغلاق،
    // فالألف هنا مساحة أمان. التقليم بياخد الأقدم من شواهد القبر
    // والتأجيلات المنتهية الأول، والإغلاق آخر حاجة تتلمس.
    public const int MaxStatesPerUser = 1000;

    public static string KindName(HomeBannerStateKind kind) => kind switch
    {
        HomeBannerStateKind.Seen => "seen",
        HomeBannerStateKind.Dismissed => "dismissed",
        HomeBannerStateKind.Snoozed => "snoozed",
        _ => "cleared"
    };

    public static bool TryParseKind(string? name, out HomeBannerStateKind kind)
    {
        kind = name?.Trim().ToLowerInvariant() switch
        {
            "seen" => HomeBannerStateKind.Seen,
            "dismissed" => HomeBannerStateKind.Dismissed,
            "snoozed" => HomeBannerStateKind.Snoozed,
            "cleared" => HomeBannerStateKind.Cleared,
            _ => default
        };
        return kind != default;
    }

    // مفاتيح البانر معروفة الشكل (confirm:<guid>، request:<guid>:pending،
    // intro). أي مفتاح بره الشكل ده يترفض بدل ما يتحفظ زبالة على الحساب.
    public static bool IsValidEventKey(string? eventKey)
    {
        if (string.IsNullOrWhiteSpace(eventKey)) return false;
        var key = eventKey.Trim();
        if (key.Length > MaxEventKeyLength) return false;
        foreach (var c in key)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not (':' or '-' or '_' or '.'))
                return false;
        }
        return true;
    }

    // وقت فعل الجهاز ما يتصدقش على علاته: ساعة جهاز مقدمة يوم
    // ما تخليش فعلها يكسب كل قرارات المستقبل، وساعة مؤخرة سنة
    // ما تخليش الفعل يضيع. بنقصه لنافذة معقولة حوالين دلوقتي.
    public static DateTime ClampUpdatedAt(DateTime updatedAtUtc, DateTime nowUtc)
    {
        var value = updatedAtUtc.Kind == DateTimeKind.Utc
            ? updatedAtUtc
            : DateTime.SpecifyKind(updatedAtUtc, DateTimeKind.Utc);
        if (value > nowUtc.AddMinutes(5)) return nowUtc;
        if (value < nowUtc.AddDays(-90)) return nowUtc.AddDays(-90);
        return value;
    }

    // الأوقات UTC دايماً، لكن اللي راجع من قاعدة البيانات Kind
    // بتاعه Unspecified فبيتبعت من غير Z والموبايل كان بيقراه
    // بتوقيت الجهاز (القاهرة +٢): تأجيل الساعتين يبان منتهي لحظة
    // وصول اللقطة والكارت المؤجل يرجع فوراً. بنعلّمها UTC صراحة.
    public static HomeBannerStateEntryDto ToDto(HomeBannerState state) => new(
        state.EventKey,
        KindName(state.Kind),
        state.SnoozedUntilUtc.HasValue
            ? DateTime.SpecifyKind(state.SnoozedUntilUtc.Value, DateTimeKind.Utc)
            : null,
        DateTime.SpecifyKind(state.UpdatedAtUtc, DateTimeKind.Utc));

    public static HomeBannerStateSnapshotDto Snapshot(IEnumerable<HomeBannerState> states) =>
        new(states.Select(ToDto).ToList());
}
