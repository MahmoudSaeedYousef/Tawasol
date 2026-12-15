using Tawasol.Domain.Enums;

namespace Tawasol.Domain.Entities;

// حالة حدث واحد في بانر الرئيسية لحساب واحد، محفوظة في الباك عشان
// «اتشاف» والإغلاق والتأجيل يتزامنوا بين أجهزة نفس الحساب، بدل ما
// كل جهاز يعيد عرض اللي اتشاف أو اتقفل على جهاز تاني. المفتاح هو
// مفتاح حدث البانر نفسه (confirm:<id>، result:<id>، intro...).
//
// الدمج بيفكر كإنسان مش آخر كتابة تكسب وخلاص:
// - الإغلاق قرار نهائي: ما حدش يرجّع حدث اتقفل، ولا «اتشاف»
//   قديمة من جهاز تاني تنزّله درجة.
// - التأجيل الساري أقوى من «اتشاف»: اللي قال «فكرني بعدين»
//   لازم الحدث يرجعله بعد المدة، فاتشاف أثناء التأجيل ما يلغيهوش.
// - «اتشاف» بعد ما التأجيل خلص، أو بعد شاهد قبر أقدم منها،
//   هي اللي تكسب لأنها قرار أحدث فعلًا.
// - شيل «اتشاف» بيشتغل على «اتشاف» بس، وما يمسش إغلاق ولا تأجيل.
public class HomeBannerState
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string EventKey { get; private set; }
    public HomeBannerStateKind Kind { get; private set; }
    public DateTime? SnoozedUntilUtc { get; private set; }

    // وقت فعل المستخدم على جهازه (مقصوص عند الباك لحدود معقولة)،
    // عشان فعل قديم وصل متأخر ما يمسحش قرار أحدث منه.
    public DateTime UpdatedAtUtc { get; private set; }

    private HomeBannerState() { }

    public HomeBannerState(
        Guid userId,
        string eventKey,
        HomeBannerStateKind kind,
        DateTime? snoozedUntilUtc,
        DateTime updatedAtUtc)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        EventKey = eventKey;
        Kind = kind;
        SnoozedUntilUtc = kind == HomeBannerStateKind.Snoozed ? snoozedUntilUtc : null;
        UpdatedAtUtc = updatedAtUtc;
    }

    public bool IsActiveSnooze(DateTime nowUtc) =>
        Kind == HomeBannerStateKind.Snoozed
        && SnoozedUntilUtc.HasValue
        && SnoozedUntilUtc.Value > nowUtc;

    // بيطبق فعل جاي من جهاز، وبيرجع true لو الحالة اتغيرت فعلًا.
    public bool TryApply(
        HomeBannerStateKind kind,
        DateTime? snoozedUntilUtc,
        DateTime updatedAtUtc,
        DateTime nowUtc)
    {
        // الإغلاق نهائي من أي جهاز وفي أي وقت.
        if (kind == HomeBannerStateKind.Dismissed)
        {
            if (Kind == HomeBannerStateKind.Dismissed)
            {
                if (updatedAtUtc <= UpdatedAtUtc) return false;
                UpdatedAtUtc = updatedAtUtc;
                return true;
            }
            return Set(kind, null, updatedAtUtc);
        }
        if (Kind == HomeBannerStateKind.Dismissed) return false;

        switch (kind)
        {
            case HomeBannerStateKind.Snoozed:
                // تأجيل خلص وقته قبل ما يوصل: مالوش معنى يتحفظ.
                if (!snoozedUntilUtc.HasValue || snoozedUntilUtc.Value <= nowUtc)
                    return false;
                if (IsActiveSnooze(nowUtc))
                {
                    // تأجيلين ساريين: الأطول يكسب، عشان ما نزعجش بدري.
                    if (snoozedUntilUtc.Value <= SnoozedUntilUtc!.Value) return false;
                    return Set(kind, snoozedUntilUtc,
                        updatedAtUtc > UpdatedAtUtc ? updatedAtUtc : UpdatedAtUtc);
                }
                return Set(kind, snoozedUntilUtc, updatedAtUtc);

            case HomeBannerStateKind.Seen:
                // أثناء التأجيل البانر مختفي أصلًا، فـ«اتشاف» جاية من
                // جهاز تاني ما تلغيش وعد «هرجع بعد المدة».
                if (IsActiveSnooze(nowUtc)) return false;
                // فعل أقدم من آخر قرار (شاهد قبر أو تأجيل خلص) ما يمسحوش.
                if (Kind != HomeBannerStateKind.Seen && updatedAtUtc <= UpdatedAtUtc)
                    return false;
                if (Kind == HomeBannerStateKind.Seen && updatedAtUtc <= UpdatedAtUtc)
                    return false;
                return Set(kind, null, updatedAtUtc);

            case HomeBannerStateKind.Cleared:
                // شيل «اتشاف» بس، وبفعل مش أقدم من «اتشاف» نفسها.
                if (Kind != HomeBannerStateKind.Seen) return false;
                if (updatedAtUtc < UpdatedAtUtc) return false;
                return Set(kind, null, updatedAtUtc);

            default:
                return false;
        }
    }

    private bool Set(HomeBannerStateKind kind, DateTime? snoozedUntilUtc, DateTime updatedAtUtc)
    {
        Kind = kind;
        SnoozedUntilUtc = kind == HomeBannerStateKind.Snoozed ? snoozedUntilUtc : null;
        UpdatedAtUtc = updatedAtUtc;
        return true;
    }
}
