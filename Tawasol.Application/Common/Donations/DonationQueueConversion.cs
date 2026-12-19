using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Common.Donations;

// قرار تأكيد طلب دفع على حالة في وجود طابور دفع، تحت قفل صف الحالة:
// فوق عتبة ٢٥٪ مفتوح للكل، وعندها أو تحتها اللي عليه الدور بس يدفع.
//
// قرار محمود (تجربة التليفونين): أي طلب دفع وصل الباك واترفض لأن
// الحالة اكتملت/حد دفع قبله/المبلغ أكبر من المتبقي لازم يرجع بكود
// مرجعي ثابت يقدر المتبرع يتواصل بيه مع الإدارة والحكيم ويتابع بيه
// وصل لحد فين، سواء الدفع اتسجل على الحالة أو ما اتسجلش. عشان كده
// التأكيد العادي نفسه (مش بس اختيار «أتممت الدفع بالفعل») بيتسجل
// طلباً محتاج اختيار المتبرع (فائض PendingDecision على المنصة،
// CaseId بـnull) بالإيصال والقناة والمبلغ والحالة المقصودة وسبب
// الرفض، ويرجع الكود والحالة في رد مهيكل. ده مش فائض صامت: مفيش
// تحويل لصدقة عامة ولا لحالة تانية من غير اختيار المتبرع الصريح
// (تحويل لحالة مشابهة أو طلب استرداد)، والحكيم يقدر يلاقيه بالكود.
//
// الاستثناء الوحيد: «مش دورك» والمبلغ لسه ينفع على الحالة — ده مش
// رفض لطلب دفع، ده قفل طابور والمتبرع يستنى دوره، فبيفضل خطأ
// NOT_YOUR_TURN من غير تسجيل. ولو اختار صراحة «أتممت الدفع
// بالفعل» مع إيصال (حوّل فعلاً بره دوره/بعد انتهاء وقته) والمبلغ
// لسه ينفع على المتبقي، بيبقى تعهد عادي على الحالة؛ الفائض بس
// لما المبلغ ما عادش ينفع عليها.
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
        // ادعاء دفع صريح بره الدور: اختيار «أتممت الدفع بالفعل» مع إيصال
        var explicitPaidClaim = hasReceipt && alreadyPaid;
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
            // حالة اكتملت/اتقفلت بعد نشرها: طلب الدفع بيتسجل محتاج
            // اختيار المتبرع بكود، مش بيترفض من غير أثر. حالة لسه
            // ما اتنشرتش أصلاً (Pending/بحث) أو مستنية هوية بتفضل
            // مرفوضة، لأن المتبرع ما شافهاش ولا دفع عليها.
            return @case.IsPublished && !@case.IsAwaitingIdentity
                    && @case.Status is CaseStatus.Fulfilled or CaseStatus.Rejected
                ? Make(false, true, @case.Status == CaseStatus.Fulfilled
                    ? SurplusCaseCompleted : SurplusCaseNotOpen)
                : Make(false, false, null, CaseCompletedCode, "لا يمكن التبرع إلا على حالة منشورة.");
        }

        if (remaining <= 0)
        {
            // حد دفع قبله والحالة اكتملت: الطلب بيتسجل بكود محتاج
            // اختيار المتبرع، سواء بعت alreadyPaid أو تأكيد عادي.
            return Make(false, true,
                own?.Status is DonationQueueEntryStatus.Expired
                    or DonationQueueEntryStatus.Left
                    ? SurplusTurnExpired
                    : SurplusCaseCompleted);
        }

        if (!queueRequired)
        {
            if (amount <= remaining)
                return Make(true, false, null);
            return Make(false, true, SurplusAmountExceedsAvailable);
        }

        if (own?.Status == DonationQueueEntryStatus.Active)
        {
            if (amount <= remaining)
                return Make(true, false, null);
            return Make(false, true, SurplusAmountExceedsAvailable);
        }

        if (explicitPaidClaim)
        {
            // حوّل فعلاً بره دوره أو بعد انتهاء وقته، بس الحالة لسه
            // مفتوحة والمبلغ ينفع على المتبقي: ده تعهد عادي على
            // الحالة مش فائض. الفائض بس لما المبلغ ما عادش ينفع
            // (الحالة اكتملت أو المبلغ أكبر من المتبقي). قرار محمود
            // ٢٠٢٦-١٢-١٦: متبقي ٨٨٢٠ واتنين حوّلوا ١٠٠٠ و١٠٠٠ في
            // نفس الوقت، الاتنين لازم يتسجلوا على الحالة.
            if (amount <= remaining)
                return Make(true, false, null);
            var reason = own?.Status is DonationQueueEntryStatus.Expired or DonationQueueEntryStatus.Left
                ? SurplusTurnExpired : SurplusNotYourTurn;
            return Make(false, true, reason);
        }

        if (amount > remaining)
        {
            return Make(false, true, SurplusAmountExceedsAvailable);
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
            ? $"فلوسك ما راحتش، هي اتبعتت فعلاً، لكن ما اتسجلتش على الحالة دي لأن وقتك انتهى وحد تاني دخل وتمم الدفع. طلب الدفع متسجل على المنصة بكود الدفع {paymentCode} وتقدر تتابع بيه وتتواصل بيه مع الإدارة والحكيم. اختار تحويله لحالة تانية مشابهة أو التواصل مع الإدارة للاسترداد، وما فيش تحويل هيحصل من غير اختيارك الصريح."
            : $"فلوسك ما راحتش، طلب الدفع اتسجل على المنصة بكود الدفع {paymentCode}، لكن ما اتسجلش على الحالة دي لأن المبلغ ما عادش متاح عليها. تقدر تتابع بالكود وتتواصل بيه مع الإدارة والحكيم، وتختار تحويله لحالة تانية مشابهة أو التواصل مع الإدارة للاسترداد. ما فيش تحويل هيحصل من غير اختيارك الصريح.";

    // نتيجة طلب الدفع في الرد المهيكل، عشان الموبايل يفرّق شاشة
    // النجاح (اتسجل ومستني الحكيم) عن شاشة محتاج اختيار المتبرع
    // من غير ما يخمّن من نص الرسالة.
    public const string OutcomePendingHakimConfirmation = "PendingHakimConfirmation";
    public const string OutcomeAwaitingDonorChoice = "AwaitingDonorChoice";

    // بعد الحسم النهائي (قبول/رفض/استرداد) الـOutcome بيبقى اسم
    // الحسم نفسه، وStatus بيقول حالة الطلب، فإعادة الإرسال بنفس
    // مفتاح منع التكرار ما بترجعش «مستني الحكيم» بعد ما اتحسم.
    public const string OutcomeSuspendedAwaitingAttachments =
        "SuspendedAwaitingAttachments";

    public static string OutcomeFor(Donation donation) =>
        donation.IsSuspended
            ? OutcomeSuspendedAwaitingAttachments
            : donation.IsSurplusAwaitingDecision
            ? OutcomeAwaitingDonorChoice
            : donation.Status != DonationStatus.Pending
                ? donation.IsSurplus
                    ? donation.SurplusResolution.ToString()
                    : donation.Status.ToString()
                : OutcomePendingHakimConfirmation;

    public static string? TrackingPathFor(string? referenceCode) =>
        string.IsNullOrWhiteSpace(referenceCode)
            ? null
            : $"/api/donations/track?code={referenceCode}";

    public static readonly string[] SurplusOptions =
        { "refund_via_administration", "redirect_with_donor_consent" };

    public const string NotYourTurnMessage =
        "لسه مش دورك. كل خطوات الدفع مقفولة طول ما فيه متبرع تاني عليه الدور، استنى دورك في الطابور. ولو أتممت الدفع بالفعل، سجّل دفعتك بالإيصال من اختيار «أتممت الدفع بالفعل».";

    public const string AmountExceedsAvailableMessage =
        "المبلغ أكبر من المتبقي على الحالة دلوقتي. جرّب مبلغ أقل أو يساوي المتبقي.";

    public const string TemporaryPendingMessage =
        "تم تسجيل دفعتك، وهي مؤقتة ومستنية تأكيد الحكيم. لو ما اتأكدتش أو اترفضت، الحالة ممكن تتفتح للتبرع تاني.";
}
