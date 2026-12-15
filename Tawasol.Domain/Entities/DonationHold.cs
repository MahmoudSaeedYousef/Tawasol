using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;

namespace Tawasol.Domain.Entities;

// حجز مؤقت على مبلغ من متبقي حالة، قبل ما المتبرع يحوّل بره السيستم
// (إنستاباي/فودافون كاش من غير integration). الحجز بيخصم من «المتاح»
// لغيره طول مهلته القصيرة، وبعدين يا يتحوّل لتعهد مستني مراجعة الحكيم،
// يا يتلغي/ينتهي فيرجع المبلغ متاح. الحجز مش تبرع ومش تعهد: مفيش
// فلوس دخلت، ومش بيتحسب في المتعهد بيه ولا في اكتمال الحالة.
public class DonationHold
{
    // المهلة الافتراضية والتمديد: ٥ دقائق، وتمديدين كحد أقصى،
    // يعني أقصى عمر للحجز الواحد ١٥ دقيقة من إنشائه مهما اتمدد.
    public const int DefaultHoldMinutes = 5;
    public const int DefaultMaxExtensions = 2;

    public Guid Id { get; private set; }
    public Guid CaseId { get; private set; }

    // صاحب الحجز: حساب مسجل، أو ضيف ببصمة جهاز (هاش، مش بيانات شخصية).
    // واحد بس من الاتنين، وOwnerKey هو الشكل الموحّد اللي بيمنع حجزين
    // نشطين لنفس الشخص على نفس الحالة (فهرس فريد مفلتر على Active).
    public Guid? DonorId { get; private set; }
    public string? GuestFingerprint { get; private set; }
    public string? GuestDeviceHash { get; private set; }
    public string OwnerKey { get; private set; } = string.Empty;

    public decimal Amount { get; private set; }

    // قناة الدفع اللي المتبرع اختارها قبل التحويل، ونوعها snapshot وقت
    // الحجز: تأكيد التبرع بيورثها لو الموبايل مبعتهاش تاني.
    public Guid TransferMethodId { get; private set; }
    public string? TransferMethodKind { get; private set; }

    public DonationHoldStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public int ExtensionsUsed { get; private set; }

    // مفتاح منع تكرار الإنشاء (مسبوق بنطاق صاحب الحجز). null = من غير مفتاح.
    public string? IdempotencyKey { get; private set; }

    // التبرع اللي الحجز اتحوّل ليه (تعهد عادي أو فائض مستني قرار الحكيم)
    public Guid? ConvertedDonationId { get; private set; }
    public DateTime? ClosedAtUtc { get; private set; }

    private DonationHold() { }

    public DonationHold(
        Guid caseId,
        Guid? donorId,
        string? guestFingerprint,
        string? guestDeviceHash,
        decimal amount,
        TransferMethod transferMethod,
        DateTime nowUtc,
        int holdMinutes = DefaultHoldMinutes,
        string? idempotencyKey = null)
    {
        if (caseId == Guid.Empty)
            throw new DomainException("معرّف الحالة مطلوب لحجز المبلغ.");
        if (amount <= 0)
            throw new DomainException("مبلغ الحجز لازم يكون أكبر من صفر.");
        if (transferMethod is null || transferMethod.Id == Guid.Empty || !transferMethod.IsEnabled)
            throw new DomainException("قناة الدفع المختارة مش متاحة. اختار قناة تانية وحاول تاني.");

        var hasUser = donorId.HasValue && donorId.Value != Guid.Empty;
        var hasGuest = !string.IsNullOrWhiteSpace(guestDeviceHash);
        if (hasUser == hasGuest)
            throw new DomainException("الحجز لازم يكون لحساب مسجل أو لضيف بمعرّف جهاز، واحد بس.");

        Id = Guid.NewGuid();
        CaseId = caseId;
        DonorId = hasUser ? donorId : null;
        GuestFingerprint = hasGuest ? guestFingerprint : null;
        GuestDeviceHash = hasGuest ? guestDeviceHash : null;
        OwnerKey = OwnerKeyFor(DonorId, GuestDeviceHash);
        Amount = amount;
        TransferMethodId = transferMethod.Id;
        TransferMethodKind = transferMethod.Kind;
        Status = DonationHoldStatus.Active;
        CreatedAtUtc = nowUtc;
        ExpiresAtUtc = nowUtc.AddMinutes(Math.Max(1, holdMinutes));
        ExtensionsUsed = 0;
        IdempotencyKey = idempotencyKey;
    }

    // مفتاح صاحب الحجز الموحّد: المسجل بمعرّفه، والضيف ببصمة جهازه
    // لوحدها (ثابتة مع تغيّر عنوان الشبكة، زي «أثري»).
    public static string OwnerKeyFor(Guid? donorId, string? guestDeviceHash) =>
        donorId.HasValue && donorId.Value != Guid.Empty
            ? $"user:{donorId.Value}"
            : $"guest:{guestDeviceHash}";

    public bool IsLiveAt(DateTime nowUtc) =>
        Status == DonationHoldStatus.Active && ExpiresAtUtc > nowUtc;

    public bool IsOwnedBy(Guid? donorId, string? guestDeviceHash) =>
        OwnerKey == OwnerKeyFor(donorId, guestDeviceHash);

    // تعديل الحجز النشط في مكانه (نفس الـholdId): مبلغ/قناة جداد من غير
    // ما يتصفّر سقف العمر، فمحدش يقدر يمدد حجزه للأبد بتعديلات صغيرة.
    // فحص إن المبلغ الجديد داخل المتاح مسؤولية الـhandler تحت قفل الحالة.
    public void Amend(decimal amount, TransferMethod transferMethod, DateTime nowUtc, int holdMinutes)
    {
        EnsureActive(nowUtc);
        if (amount <= 0)
            throw new DomainException("مبلغ الحجز لازم يكون أكبر من صفر.");
        if (transferMethod is null || transferMethod.Id == Guid.Empty || !transferMethod.IsEnabled)
            throw new DomainException("قناة الدفع المختارة مش متاحة. اختار قناة تانية وحاول تاني.");

        Amount = amount;
        TransferMethodId = transferMethod.Id;
        TransferMethodKind = transferMethod.Kind;

        var refreshed = nowUtc.AddMinutes(Math.Max(1, holdMinutes));
        var cap = AbsoluteCapUtc(holdMinutes, DefaultMaxExtensions);
        if (refreshed > ExpiresAtUtc)
            ExpiresAtUtc = refreshed < cap ? refreshed : cap;
    }

    // آخر وقت ممكن الحجز يعيش ليه: مهلة أولى + تمديداتها، من الإنشاء
    public DateTime AbsoluteCapUtc(int holdMinutes, int maxExtensions) =>
        CreatedAtUtc.AddMinutes(Math.Max(1, holdMinutes) * (1 + Math.Max(0, maxExtensions)));

    // تمديد بالـheartbeat: بيتمدّد بس لما المهلة قربت تخلص، عشان نبضات
    // متكررة بدري ما تحرقش التمديدين. بيرجع true لو المهلة اتمددت فعلاً.
    public bool TryExtend(DateTime nowUtc, int holdMinutes, int maxExtensions)
    {
        if (!IsLiveAt(nowUtc))
            return false;
        if (ExtensionsUsed >= Math.Max(0, maxExtensions))
            return false;

        // لسه بدري: أكتر من ٩٠ ثانية باقية، مفيش داعي نستهلك تمديد
        if (ExpiresAtUtc - nowUtc > TimeSpan.FromSeconds(90))
            return false;

        var candidate = nowUtc.AddMinutes(Math.Max(1, holdMinutes));
        var cap = AbsoluteCapUtc(holdMinutes, maxExtensions);
        var next = candidate < cap ? candidate : cap;
        if (next <= ExpiresAtUtc)
            return false;

        ExpiresAtUtc = next;
        ExtensionsUsed++;
        return true;
    }

    public void Cancel(DateTime nowUtc)
    {
        if (Status != DonationHoldStatus.Active)
            return;
        Status = DonationHoldStatus.Cancelled;
        ClosedAtUtc = nowUtc;
    }

    // انتهاء المهلة: بيحرر المبلغ. بيتنادى من الجوب الخلفي، أو كسولاً
    // أول ما أي عملية على نفس الحالة تلاحظ إن المهلة عدّت.
    public bool ExpireIfDue(DateTime nowUtc)
    {
        if (Status != DonationHoldStatus.Active || ExpiresAtUtc > nowUtc)
            return false;
        Status = DonationHoldStatus.Expired;
        ClosedAtUtc = nowUtc;
        return true;
    }

    // تحويل الحجز لتعهد/فائض اتسجل فعلاً: من اللحظة دي المبلغ بيتحسب
    // في التعهد نفسه، والحجز بيخرج من المتاح عشان ما يتخصمش مرتين.
    public void MarkConverted(Guid donationId, DateTime nowUtc)
    {
        EnsureActive(nowUtc);
        if (donationId == Guid.Empty)
            throw new DomainException("معرّف التبرع مطلوب لتحويل الحجز.");
        Status = DonationHoldStatus.Converted;
        ConvertedDonationId = donationId;
        ClosedAtUtc = nowUtc;
    }

    private void EnsureActive(DateTime nowUtc)
    {
        if (Status != DonationHoldStatus.Active)
            throw new DomainException("الحجز ده مش نشط.");
        if (ExpiresAtUtc <= nowUtc)
            throw new DomainException("مهلة الحجز خلصت.");
    }
}
