using Tawasol.Application.DTOs.Donations;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Common.Donations;

// قواعد طابور دفع الحالة: بيشتغل بس لما الباقي على الاكتمال (بعد
// المحصّل والتعهدات المستنية) يبقى ٢٥٪ أو أقل من الهدف. واحد نشط
// بس، دوره ٣ دقائق من غير تمديد، والمستني كل الكنترول مقفولة عليه.
// الانتهاء من الباك والـheartbeat ما بيمدّدش. كل الدوال على كيانات
// متتبعة تحت قفل صف الحالة.
public static class DonationQueueRules
{
    public const decimal QueueThresholdRatio = 0.25m;

    public const string TemporaryPaymentNotice =
        "الدفع ده مؤقت ومستني تأكيد الحكيم. لو ما اتأكدش أو اترفض، الحالة ممكن تتفتح للتبرع تاني، واللي ما لحقش يتبرع المرة دي ممكن يبقى له فرصة تانية على نفس الحالة.";

    public static decimal Remaining(Case @case, decimal pendingPledgedAmount) =>
        Math.Max(0m, @case.TargetAmount - @case.CollectedAmount - pendingPledgedAmount);

    public static bool QueueRequired(Case @case, decimal pendingPledgedAmount) =>
        @case.TargetAmount > 0
        && Remaining(@case, pendingPledgedAmount) <= @case.TargetAmount * QueueThresholdRatio;

    public sealed record NormalizeResult(
        bool Changed, DonationQueueEntry? NewlyActivated, List<DonationQueueEntry> Live);

    public static NormalizeResult Normalize(
        Case @case, decimal pendingPledgedAmount,
        List<DonationQueueEntry> liveEntries, DateTime nowUtc)
    {
        var changed = false;
        DonationQueueEntry? newlyActivated = null;
        var remaining = Remaining(@case, pendingPledgedAmount);

        if (@case.Status != CaseStatus.Published || !QueueRequired(@case, pendingPledgedAmount))
        {
            foreach (var entry in liveEntries.Where(e => e.IsLive))
            {
                entry.Release(nowUtc);
                changed = true;
            }
            return new NormalizeResult(changed, null, new List<DonationQueueEntry>());
        }

        foreach (var entry in liveEntries.Where(e => e.IsLive).ToList())
        {
            if (entry.IsTurnExpiredAt(nowUtc) || entry.IsStaleAt(nowUtc))
            {
                entry.Expire(nowUtc);
                changed = true;
            }
        }

        var live = Ordered(liveEntries.Where(e => e.IsLive));

        if (remaining <= 0)
        {
            foreach (var entry in live.Where(e => e.Status == DonationQueueEntryStatus.Active))
            {
                entry.Release(nowUtc);
                changed = true;
            }
            return new NormalizeResult(changed, null, Ordered(liveEntries.Where(e => e.IsLive)));
        }

        if (!live.Any(e => e.Status == DonationQueueEntryStatus.Active))
        {
            var next = live.FirstOrDefault(e => e.Status == DonationQueueEntryStatus.Waiting);
            if (next is not null)
            {
                next.Activate(nowUtc);
                newlyActivated = next;
                changed = true;
            }
        }

        return new NormalizeResult(changed, newlyActivated, Ordered(liveEntries.Where(e => e.IsLive)));
    }

    // وقت الانتهاء UTC دايماً، لكن اللي راجع من قاعدة البيانات
    // Kind بتاعه Unspecified فبيتبعت من غير Z والموبايل كان بيقراه
    // بتوقيت الجهاز فيبان منتهي. بنعلّمه UTC صراحة قبل الإرسال.
    public static DateTime? Utc(DateTime? value) =>
        value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : null;

    public static List<DonationQueueEntry> Ordered(IEnumerable<DonationQueueEntry> entries) =>
        entries.OrderBy(e => e.JoinedAtUtc).ThenBy(e => e.Id).ToList();

    public static (int? Position, int PeopleAhead) PositionOf(
        List<DonationQueueEntry> liveOrdered, DonationQueueEntry? entry)
    {
        if (entry is null || !entry.IsLive)
            return (null, 0);
        var index = liveOrdered.FindIndex(e => e.Id == entry.Id);
        return index < 0 ? (null, 0) : (index + 1, index);
    }

    public static DonationQueueStatusDto BuildStatus(
        Case @case, decimal pendingPledgedAmount, List<DonationQueueEntry> liveOrdered,
        DonationQueueEntry? ownEntry, DateTime nowUtc,
        Case? suggestedCase = null, string? message = null)
    {
        var remaining = Remaining(@case, pendingPledgedAmount);
        var queueRequired = QueueRequired(@case, pendingPledgedAmount)
            && @case.Status == CaseStatus.Published;
        var isCompleted = @case.Status == CaseStatus.Fulfilled;
        var isAwaiting = @case.Status == CaseStatus.Published && remaining <= 0;
        var active = liveOrdered.FirstOrDefault(e => e.Status == DonationQueueEntryStatus.Active);
        var (position, peopleAhead) = PositionOf(liveOrdered, ownEntry);
        var isActive = ownEntry?.Status == DonationQueueEntryStatus.Active;

        // مهلة صاحب المكان خلصت والحالة اكتملت بحد تاني: الحالة
        // «منتهي» عشان «أتممت الدفع بالفعل» تفضل متاحة، واكتمال
        // الحالة بيبان في IsCompleted/المتبقي لباقي النص.
        var state = ownEntry?.Status == DonationQueueEntryStatus.Expired && isCompleted
            ? "expired"
            : isCompleted ? "case_completed"
            : !queueRequired ? "open"
            : ownEntry?.Status switch
            {
                DonationQueueEntryStatus.Active => "active",
                DonationQueueEntryStatus.Waiting => isAwaiting ? "awaiting_confirmation" : "waiting",
                DonationQueueEntryStatus.Expired => "expired",
                DonationQueueEntryStatus.Left => "left",
                DonationQueueEntryStatus.Completed => "completed",
                DonationQueueEntryStatus.Released => "open",
                _ => isAwaiting ? "awaiting_confirmation" : "waiting"
            };

        return new DonationQueueStatusDto(
            @case.Id, queueRequired, queueRequired && !isActive, state,
            ownEntry?.Id, position, peopleAhead, isActive,
            isActive ? Utc(ownEntry!.ExpiresAtUtc) : null,
            isActive && ownEntry!.ExpiresAtUtc.HasValue
                ? Math.Max(0, (int)Math.Ceiling((ownEntry.ExpiresAtUtc.Value - nowUtc).TotalSeconds))
                : 0,
            @case.TargetAmount, remaining, liveOrdered.Count,
            active is not null, Utc(active?.ExpiresAtUtc),
            isAwaiting, isCompleted,
            suggestedCase?.Id, suggestedCase?.Title,
            ownEntry?.Status is DonationQueueEntryStatus.Expired or DonationQueueEntryStatus.Left
                || (queueRequired && ownEntry is null),
            message ?? DefaultMessage(state, peopleAhead),
            TemporaryPaymentNotice);
    }

    public static string DefaultMessage(string state, int peopleAhead) => state switch
    {
        "open" => "الحالة مفتوحة للتبرع من غير طابور.",
        "active" => "دورك دلوقتي: عندك ٣ دقائق تكمل الدفع فيهم.",
        "waiting" => peopleAhead > 0
            ? $"في {peopleAhead} قدامك بيتبرعوا دلوقتي. استنى دورك، وكل خطوات الدفع مقفولة لحد ما ييجي دورك."
            : "استنى دورك، وكل خطوات الدفع مقفولة لحد ما ييجي دورك.",
        "expired" => "مهلة الدفع انتهت. تقدر تحاول الدفع مرة أخرى من آخر الطابور، أو لو أتممت الدفع بالفعل سجّل دفعتك بالإيصال.",
        "left" => "خرجت من الطابور. لو دخلت تاني هتبقى في آخر الطابور.",
        "completed" => "تم تسجيل دفعتك، وهي مؤقتة ومستنية تأكيد الحكيم.",
        "awaiting_confirmation" => "الحالة اكتملت بالتعهدات ومستنية تأكيد الحكيم. الدفع مؤقت، ولو التعهد اترفض الحالة هتتفتح تاني وممكن يبقى لك فرصة.",
        "case_completed" => "الحالة دي اكتملت. تقدر تكمل على حالة تانية.",
        _ => "استنى دورك."
    };

    public static DonationQueueChangedDto BuildBroadcast(
        Case @case, decimal pendingPledgedAmount, List<DonationQueueEntry> liveOrdered,
        string reason, Case? suggestedCase = null, string? message = null)
    {
        var remaining = Remaining(@case, pendingPledgedAmount);
        var active = liveOrdered.FirstOrDefault(e => e.Status == DonationQueueEntryStatus.Active);
        var isAwaiting = @case.Status == CaseStatus.Published && remaining <= 0;

        return new DonationQueueChangedDto(
            @case.Id, reason,
            QueueRequired(@case, pendingPledgedAmount) && @case.Status == CaseStatus.Published,
            @case.TargetAmount, remaining, liveOrdered.Count,
            active is not null, Utc(active?.ExpiresAtUtc),
            isAwaiting, @case.Status == CaseStatus.Fulfilled,
            suggestedCase?.Id, suggestedCase?.Title,
            message ?? reason switch
            {
                "payment_completed" => isAwaiting
                    ? "عملية دفع تمت والحالة اكتملت بالتعهدات، وهي مستنية تأكيد الحكيم. لو التعهد اترفض الحالة هتتفتح تاني."
                    : $"عملية دفع تمت، والمتبقي على الحالة بقى {remaining} جنيه. الدفع مؤقت ومستني تأكيد الحكيم.",
                "case_reopened" => "الحالة اتفتحت للتبرع تاني بعد رفض التعهد اللي كان قافلها. اللي ما لحقش قبل كده له فرصة تانية دلوقتي.",
                "turn_started" => "الدور اتنقل للمتبرع اللي عليه الدور.",
                "turn_expired" => "وقت المتبرع اللي كان عليه الدور خلص، والدور بيتنقل للي بعده.",
                _ => "طابور الدفع اتحدّث."
            },
            TemporaryPaymentNotice);
    }

    public static async Task PublishAsync(
        ICaseUpdateService caseUpdateService, DonationQueueChangedDto broadcast,
        DonationQueueEntry? newlyActivated = null)
    {
        try
        {
            var task = caseUpdateService.NotifyDonationQueueChangedAsync(broadcast);
            if (task is not null)
                await task;
            if (newlyActivated?.DonorId is { } donorId)
            {
                var turnTask = caseUpdateService.NotifyDonationQueueTurnStartedAsync(
                    donorId, broadcast.CaseId, Utc(newlyActivated.ExpiresAtUtc));
                if (turnTask is not null)
                    await turnTask;
            }
        }
        catch
        {
            // البث طرفي: الـGET هو مصدر الحقيقة الاحتياطي
        }
    }
}

