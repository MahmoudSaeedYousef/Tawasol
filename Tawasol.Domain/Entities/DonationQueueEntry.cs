using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;

namespace Tawasol.Domain.Entities;

// مكان متبرع في طابور دفع حالة باقي عليها ٢٥٪ أو أقل من هدفها.
// واحد بس Active في المرة وله ٣ دقائق من أول ما ييجي دوره، من غير
// أي تمديد (ولا عند رفع الإيصال). اللي مستني ما يجهزش مبلغ ولا قناة
// وكل الكنترول مقفولة عليه. الدخول نفسه مش تبرع ومش تعهد: مفيش
// فلوس دخلت، ومش بيتحسب في المتعهد بيه ولا في اكتمال الحالة.
// الصف بيتحفظ بعد انتهاء الدور كجمهور مهتم بالحالة لغرض واحد:
// إبلاغه لو التعهد اللي قفل الحالة اترفض والحالة اتفتحت تاني.
public class DonationQueueEntry
{
    public const int TurnMinutes = 3;
    public const int HeartbeatStaleSeconds = 90;

    public Guid Id { get; private set; }
    public Guid CaseId { get; private set; }
    public Guid? DonorId { get; private set; }
    public string? GuestFingerprint { get; private set; }
    public string? GuestDeviceHash { get; private set; }
    public string OwnerKey { get; private set; } = string.Empty;
    public DonationQueueEntryStatus Status { get; private set; }
    public DateTime JoinedAtUtc { get; private set; }
    public DateTime LastSeenAtUtc { get; private set; }
    public DateTime? ActivatedAtUtc { get; private set; }
    public DateTime? ExpiresAtUtc { get; private set; }
    public string? IdempotencyKey { get; private set; }
    public Guid? CompletedDonationId { get; private set; }
    public DateTime? ClosedAtUtc { get; private set; }

    private DonationQueueEntry() { }

    public DonationQueueEntry(
        Guid caseId, Guid? donorId, string? guestFingerprint,
        string? guestDeviceHash, DateTime nowUtc, string? idempotencyKey = null)
    {
        if (caseId == Guid.Empty)
            throw new DomainException("معرّف الحالة مطلوب لدخول طابور الدفع.");
        var hasUser = donorId.HasValue && donorId.Value != Guid.Empty;
        var hasGuest = !string.IsNullOrWhiteSpace(guestDeviceHash);
        if (hasUser == hasGuest)
            throw new DomainException("مكان الطابور لازم يكون لحساب مسجل أو لضيف بمعرّف جهاز، واحد بس.");

        Id = Guid.NewGuid();
        CaseId = caseId;
        DonorId = hasUser ? donorId : null;
        GuestFingerprint = hasGuest ? guestFingerprint : null;
        GuestDeviceHash = hasGuest ? guestDeviceHash : null;
        OwnerKey = OwnerKeyFor(DonorId, GuestDeviceHash);
        Status = DonationQueueEntryStatus.Waiting;
        JoinedAtUtc = nowUtc;
        LastSeenAtUtc = nowUtc;
        IdempotencyKey = idempotencyKey;
    }

    public static string OwnerKeyFor(Guid? donorId, string? guestDeviceHash) =>
        donorId.HasValue && donorId.Value != Guid.Empty
            ? $"user:{donorId.Value}"
            : $"guest:{guestDeviceHash}";

    public bool IsLive =>
        Status is DonationQueueEntryStatus.Waiting or DonationQueueEntryStatus.Active;

    public bool IsOwnedBy(Guid? donorId, string? guestDeviceHash) =>
        OwnerKey == OwnerKeyFor(donorId, guestDeviceHash);

    public bool IsStaleAt(DateTime nowUtc) =>
        IsLive && LastSeenAtUtc < nowUtc.AddSeconds(-HeartbeatStaleSeconds);

    public bool IsTurnExpiredAt(DateTime nowUtc) =>
        Status == DonationQueueEntryStatus.Active
        && ExpiresAtUtc.HasValue && ExpiresAtUtc.Value <= nowUtc;

    public void Activate(DateTime nowUtc)
    {
        if (Status != DonationQueueEntryStatus.Waiting)
            return;
        Status = DonationQueueEntryStatus.Active;
        ActivatedAtUtc = nowUtc;
        ExpiresAtUtc = nowUtc.AddMinutes(TurnMinutes);
        LastSeenAtUtc = nowUtc;
    }

    // نبضة «لسه موجود»: بتحدّث آخر ظهور بس، ومش بتمدّد الدور أبداً
    public void Touch(DateTime nowUtc)
    {
        if (IsLive && nowUtc > LastSeenAtUtc)
            LastSeenAtUtc = nowUtc;
    }

    public void Leave(DateTime nowUtc) => Close(DonationQueueEntryStatus.Left, nowUtc);
    public void Expire(DateTime nowUtc) => Close(DonationQueueEntryStatus.Expired, nowUtc);
    public void Release(DateTime nowUtc) => Close(DonationQueueEntryStatus.Released, nowUtc);

    public void Complete(Guid donationId, DateTime nowUtc)
    {
        if (!IsLive)
            return;
        if (donationId == Guid.Empty)
            throw new DomainException("معرّف التبرع مطلوب لإتمام الدور.");
        CompletedDonationId = donationId;
        Close(DonationQueueEntryStatus.Completed, nowUtc);
    }

    private void Close(DonationQueueEntryStatus status, DateTime nowUtc)
    {
        if (!IsLive)
            return;
        Status = status;
        ClosedAtUtc = nowUtc;
    }
}
