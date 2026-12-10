using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;

namespace Tawasol.Domain.Entities;

public class InKindDonation
{
    public Guid Id { get; private set; }
    public Guid DonorId { get; private set; }
    public Guid CaseItemId { get; private set; }
    public ItemCondition ItemCondition { get; private set; }
    public int Quantity { get; set; } = 0;
    public DonationStatus Status { get; set; }
    public string? EvidencePhotoUrl { get; private set; }
    public string? DeliveryPhotoUrl { get; private set; }
    public bool LocationVerificationSkipped { get; private set; }
    public DateTime CreatedAt { get; private set; }

    // وقت ما اتبعت تذكير الـ 24 ساعة، ووقت ما اتبعت التذكير الأخير قبل الإلغاء.
    // موجودين عشان كل تذكير يتبعت مرة واحدة بس مش مع كل تشغيل للجوب.
    public DateTime? ReminderSentAt { get; private set; }
    public DateTime? FinalReminderSentAt { get; private set; }

    // المتعهد اختار يخفي هويته: الاسم بيتحجب عن الناس، والكمية بتفضل ظاهرة،
    // والحكيم وصاحب التعهد بيشوفوا الاسم الحقيقي.
    public bool IsAnonymous { get; private set; }

    private InKindDonation() { }

    public InKindDonation(Guid donorId, Guid caseItemId, ItemCondition itemCondition,int quantity, string? evidencePhotoUrl = null, bool isAnonymous = false)
    {
        Id = Guid.NewGuid();
        DonorId = donorId;
        CaseItemId = caseItemId;
        ItemCondition = itemCondition;
        Quantity = quantity;
        EvidencePhotoUrl = evidencePhotoUrl;
        IsAnonymous = isAnonymous;
        Status = DonationStatus.Pending;
        CreatedAt = DateTime.UtcNow;
    }

    public void Verify()
    {
        if (Status != DonationStatus.Pending) throw new DomainException("Only pending donations can be verified.");
        Status = DonationStatus.Verified;
    }

    public void MarkAsDelivered(string deliveryPhotoUrl, bool locationVerificationSkipped = false)
    {
        if (Status != DonationStatus.Verified && Status != DonationStatus.Pending) throw new DomainException("Donation must be verified or pending to be marked as delivered.");
        if (string.IsNullOrWhiteSpace(deliveryPhotoUrl)) throw new DomainException("A delivery photo is required to mark as delivered.");
        
        DeliveryPhotoUrl = deliveryPhotoUrl;
        LocationVerificationSkipped = locationVerificationSkipped;
        Status = DonationStatus.Delivered;
    }

    // تعليم إن التذكير اتبعت (isFinal = التذكير الأخير قبل الإلغاء)
    public void MarkReminderSent(bool isFinal)
    {
        if (isFinal)
            FinalReminderSentAt = DateTime.UtcNow;
        else
            ReminderSentAt = DateTime.UtcNow;
    }

    public void Reject()
    {
        if (Status != DonationStatus.Pending) throw new DomainException("Only pending donations can be rejected.");
        Status = DonationStatus.Rejected;
    }
}
