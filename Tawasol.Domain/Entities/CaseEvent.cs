namespace Tawasol.Domain.Entities;

// حدث واحد على الحالة: بيتسجل تلقائياً مع أي تعديل عليها، وبيتشال معاها لو اتحذفت.
public class CaseEvent
{
    public Guid Id { get; private set; }
    public Guid CaseId { get; private set; }
    public DateTime OccurredAt { get; private set; }
    public string EventType { get; private set; } = string.Empty;
    public Guid? ActorId { get; private set; }
    public string? ActorRole { get; private set; }
    public string? FromStatus { get; private set; }
    public string? ToStatus { get; private set; }
    public string? EntityType { get; private set; }
    public Guid? EntityId { get; private set; }
    public string Summary { get; private set; } = string.Empty;
    public string? Data { get; private set; }

    private CaseEvent()
    {
    }

    public CaseEvent(
        Guid caseId,
        string eventType,
        string summary,
        Guid? actorId = null,
        string? actorRole = null,
        string? fromStatus = null,
        string? toStatus = null,
        string? entityType = null,
        Guid? entityId = null,
        string? data = null)
    {
        Id = Guid.NewGuid();
        CaseId = caseId;
        OccurredAt = DateTime.UtcNow;
        EventType = eventType;
        Summary = summary;
        ActorId = actorId;
        ActorRole = actorRole;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        EntityType = entityType;
        EntityId = entityId;
        Data = data;
    }

    // الحدث اللي بيتحط من الهاندلر بياخد الفاعل من التوكن وقت الحفظ
    public void SetActor(Guid? actorId, string? actorRole)
    {
        if (ActorId != null || actorId == null) return;

        ActorId = actorId;
        ActorRole = actorRole;
    }
}

// أنواع الأحداث في مكان واحد، عشان اللي بيسجّل واللي بيقرأ يستخدموا نفس القيم.
public static class CaseEventTypes
{
    public const string CaseCreated = "CaseCreated";
    public const string CaseDeleted = "CaseDeleted";
    public const string StatusChanged = "StatusChanged";
    public const string CasePublished = "CasePublished";
    public const string CaseRejected = "CaseRejected";
    public const string CaseClosed = "CaseClosed";
    public const string CaseFulfilled = "CaseFulfilled";
    public const string CasePublishSuspended = "CasePublishSuspended";
    public const string CasePublishRestored = "CasePublishRestored";
    public const string ResearchRequested = "ResearchRequested";
    public const string ItemDelivered = "ItemDelivered";
    public const string TitleUpdated = "TitleUpdated";
    public const string DescriptionUpdated = "DescriptionUpdated";
    public const string TargetAmountUpdated = "TargetAmountUpdated";
    public const string UrgencyChanged = "UrgencyChanged";
    public const string ItemAdded = "ItemAdded";
    public const string ItemUpdated = "ItemUpdated";
    public const string ItemRemoved = "ItemRemoved";
    public const string AttachmentAdded = "AttachmentAdded";
    public const string AttachmentRemoved = "AttachmentRemoved";
    public const string ReportSubmitted = "ReportSubmitted";
    public const string DonationCreated = "DonationCreated";
    public const string DonationStatusChanged = "DonationStatusChanged";
    public const string DonationDeleted = "DonationDeleted";
    public const string PledgeCreated = "PledgeCreated";
    public const string PledgeStatusChanged = "PledgeStatusChanged";
    public const string PledgeDeleted = "PledgeDeleted";
    public const string DeliveryConfirmed = "DeliveryConfirmed";

    // ملاحظة كتبها الحكيم بنفسه على الحالة (سبب أي إجراء عمله)
    public const string NoteAdded = "NoteAdded";
}

// أسماء الكيانات اللي الحدث ممكن يكون مربوط بيها.
public static class CaseEventEntities
{
    public const string Case = "Case";
    public const string CaseItem = "CaseItem";
    public const string CaseAttachment = "CaseAttachment";
    public const string VerificationReport = "VerificationReport";
    public const string Donation = "Donation";
    public const string InKindDonation = "InKindDonation";
}
