using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Common.Donations;

// قرار تأكيد تبرع على حالة في وجود طابور دفع، تحت قفل صف الحالة:
// فوق عتبة ٢٥٪ مفتوح للكل، عندها أو تحتها اللي عليه الدور بس
// يدفع، و«أتممت الدفع بالفعل» بالإيصال فائض بكود دفع من غير خصم
// من متبقي الحالة ولا ضياع للإيصال، في أي نسبة من الحالة مش
// نطاق الطابور بس: التأكيد العادي اللي يوصل بعد ما حد دفع قبله
// والمتبقي ما كفاش بيترفض CASE_COMPLETED/AMOUNT_EXCEEDS_AVAILABLE
// والموبايل يعرض اختيار التواصل/التحويل، واختيار «أتممت الدفع
// بالفعل» بالإيصال بيسجله فائض مستني تحويل لحالة تانية بموافقة
// المتبرع أو استرداد يتابعه الحكيم بالكود. وجود الإيصال لوحده
// مش فائض: الإيصال إلزامي في التدفق العادي، فالفائض لازم اختيار
// صريح alreadyPaid، وإلا التبرع اللي ما يلاقيش متبقي بيترفض عادي.
public static class DonationQueueConversion
{
    public const string SurplusCaseCompleted = "CASE_COMPLETED";
    public const string SurplusCaseNotOpen = "CASE_NOT_OPEN";
    public const string SurplusAmountExceedsAvailable = "AMOUNT_EXCEEDS_AVAILABLE";
    public const string SurplusTurnExpired = "TURN_EXPIRED";
    public const string SurplusNotYourTurn = "NOT_YOUR_TURN";
    public const string NotYourTurnCode = "NOT_YOUR_TURN";
    public const string AmountExceedsAvailableCode = "AMOUNT_EXCEEDS_AVAILABLE";
    public const string QueueEntryInvalidCode = "QUEUE_ENTRY_INVALID";
    public const string CaseCompletedCode = "CASE_COMPLETED";

    public record Decision(
        bool Fits, bool IsSurplus, string? SurplusReason,
        string? ErrorCode, string? ErrorMessage,
        DonationQueueEntry? OwnEntry, bool QueueRequired,
        decimal RemainingBefore, bool Changed,
        DonationQueueEntry? NewlyActivated,
        List<DonationQueueEntry> LiveEntries,
        List<DonationQueueEntry> AllEntries);

    public static async Task<Decision> EvaluateAsync(
        IDonationQueueRepository? queueRepository, Case @case, decimal amount,
        Guid? queueEntryId, Guid? donorId, string? guestDeviceHash,
        bool hasReceipt, bool alreadyPaid, decimal pendingPledgedAmount,
        DateTime nowUtc, CancellationToken ct)
    {
        var entries = queueRepository is null
            ? new List<DonationQueueEntry>()
            : await queueRepository.ListLiveByCaseAsync(@case.Id, ct);
        var normalized = DonationQueueRules.Normalize(@case, pendingPledgedAmount, entries, nowUtc);
        var remaining = DonationQueueRules.Remaining(@case, pendingPledgedAmount);
        var canSurplus = hasReceipt && alreadyPaid;
        var queueRequired = DonationQueueRules.QueueRequired(@case, pendingPledgedAmount)
            && @case.Status == CaseStatus.Published;

        DonationQueueEntry? own = null;
        var suppliedInvalid = false;
        if (queueEntryId.HasValue)
        {
            own = entries.FirstOrDefault(e => e.Id == queueEntryId.Value);
            if (own is null && queueRepository is not null)
                own = await queueRepository.GetByIdAsync(queueEntryId.Value, ct);
            if (own is null || own.CaseId != @case.Id || !own.IsOwnedBy(donorId, guestDeviceHash))
            {
                suppliedInvalid = true;
                own = null;
            }
        }
        own ??= entries.Where(e => e.IsOwnedBy(donorId, guestDeviceHash))
            .OrderByDescending(e => e.JoinedAtUtc).FirstOrDefault();

        Decision Make(bool fits, bool surplus, string? reason,
            string? errorCode = null, string? errorMessage = null) => new(
            fits, surplus, reason, errorCode, errorMessage, own,
            queueRequired, remaining, normalized.Changed,
            normalized.NewlyActivated, normalized.Live, entries);

        if (@case.Status != CaseStatus.Published)
        {
            return canSurplus && @case.IsPublished && !@case.IsAwaitingIdentity
                ? Make(false, true, @case.Status == CaseStatus.Fulfilled
                    ? SurplusCaseCompleted : SurplusCaseNotOpen)
                : Make(false, false, null, CaseCompletedCode, "لا يمكن التبرع إلا على حالة منشورة.");
        }

        if (remaining <= 0)
        {
            return canSurplus
                ? Make(false, true,
                    alreadyPaid && own?.Status is DonationQueueEntryStatus.Expired
                        or DonationQueueEntryStatus.Left
                        ? SurplusTurnExpired
                        : SurplusCaseCompleted)
                : Make(false, false, null, CaseCompletedCode,
                    "الحالة اكتملت بالتعهدات ومستنية تأكيد الحكيم. الدفع مؤقت، ولو التعهد اترفض الحالة هتتفتح تاني وممكن يبقى لك فرصة.");
        }

        if (!queueRequired)
        {
            if (amount <= remaining)
                return Make(true, false, null);
            return canSurplus
                ? Make(false, true, SurplusAmountExceedsAvailable)
                : Make(false, false, null, AmountExceedsAvailableCode, AmountExceedsAvailableMessage);
        }

        if (own?.Status == DonationQueueEntryStatus.Active)
        {
            if (amount <= remaining)
                return Make(true, false, null);
            return canSurplus
                ? Make(false, true, SurplusAmountExceedsAvailable)
                : Make(false, false, null, AmountExceedsAvailableCode, AmountExceedsAvailableMessage);
        }

        if (hasReceipt && alreadyPaid)
        {
            var reason = own?.Status is DonationQueueEntryStatus.Expired or DonationQueueEntryStatus.Left
                ? SurplusTurnExpired : SurplusNotYourTurn;
            return Make(false, true, reason);
        }

        if (amount > remaining)
        {
            return canSurplus
                ? Make(false, true, SurplusAmountExceedsAvailable)
                : Make(false, false, null, AmountExceedsAvailableCode,
                    AmountExceedsAvailableMessage);
        }

        if (suppliedInvalid && queueEntryId.HasValue)
            return Make(false, false, null, QueueEntryInvalidCode,
                "مكانك في الطابور مش صالح. ادخل الطابور من صفحة الدفع واستنى دورك.");

        return Make(false, false, null, NotYourTurnCode, NotYourTurnMessage);
    }

    public static DonationQueueRules.NormalizeResult AfterPayment(
        Case @case, decimal pendingPledgedAfter, Decision decision,
        Guid donationId, DateTime nowUtc)
    {
        if (decision.OwnEntry is { IsLive: true } own)
        {
            if (own.Status == DonationQueueEntryStatus.Active)
                own.Complete(donationId, nowUtc);
            else
                own.Leave(nowUtc);
        }
        return DonationQueueRules.Normalize(@case, pendingPledgedAfter, decision.AllEntries, nowUtc);
    }

    public static void ApplyTransferMethod(Donation donation, TransferMethod? suppliedMethod)
    {
        if (suppliedMethod is not null)
            donation.RecordTransferMethod(suppliedMethod);
    }

    public static string SurplusMessage(string? paymentCode, string? reason) =>
        reason == SurplusTurnExpired
            ? $"فلوسك ما راحتش، هي اتبعتت فعلاً، لكن ما اتسجلتش على الحالة دي لأن وقتك انتهى وحد تاني دخل وتمم الدفع. دفعتك متسجلة على المنصة بكود الدفع {paymentCode} وتقدر تتأكد بيه إنها وصلت لحساب المنصة. تواصل مع الإدارة للاسترداد، أو وافق على تحويلها لحالة تانية."
            : $"فلوسك ما راحتش، هي اتبعتت فعلاً واتسجلت على المنصة بكود الدفع {paymentCode}، لكن ما اتسجلتش على الحالة دي لأن المبلغ ما عادش متاح عليها. تقدر تتأكد بالكود إنها وصلت لحساب المنصة، وتتواصل مع الإدارة للاسترداد أو توافق على تحويلها لحالة تانية.";

    public static readonly string[] SurplusOptions =
        { "refund_via_administration", "redirect_with_donor_consent" };

    public const string NotYourTurnMessage =
        "لسه مش دورك. كل خطوات الدفع مقفولة طول ما فيه متبرع تاني عليه الدور، استنى دورك في الطابور. ولو أتممت الدفع بالفعل، سجّل دفعتك بالإيصال من اختيار «أتممت الدفع بالفعل».";

    public const string AmountExceedsAvailableMessage =
        "المبلغ أكبر من المتبقي على الحالة دلوقتي. جرّب مبلغ أقل أو يساوي المتبقي.";

    public const string TemporaryPendingMessage =
        "تم تسجيل دفعتك، وهي مؤقتة ومستنية تأكيد الحكيم. لو ما اتأكدتش أو اترفضت، الحالة ممكن تتفتح للتبرع تاني.";
}
