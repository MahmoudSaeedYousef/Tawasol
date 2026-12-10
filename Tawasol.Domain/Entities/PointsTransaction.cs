using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;

namespace Tawasol.Domain.Entities;

// سجل حركة نقاط: مين، إمتى، ليه، كام، ومرتبط بأنهي حالة/تعهد/تبرع.
// السجل للقراءة والتتبع فقط، ورصيد المستخدم نفسه لسه في User.Points.
public class PointsTransaction
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public int Points { get; private set; }
    public PointsTransactionReason Reason { get; private set; }
    public PointsReferenceType? ReferenceType { get; private set; }
    public Guid? ReferenceId { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private PointsTransaction() { }

    public PointsTransaction(Guid userId, int points, PointsTransactionReason reason,
        PointsReferenceType? referenceType = null, Guid? referenceId = null)
    {
        if (points <= 0)
            throw new DomainException("Points to award must be greater than zero.");

        // النوع والمعرّف بيتسجلوا مع بعض أو مفيش خالص، عشان السجل يفضل مفهوم
        if (referenceType.HasValue != referenceId.HasValue)
            throw new DomainException("Reference type and reference id must be provided together.");

        Id = Guid.NewGuid();
        UserId = userId;
        Points = points;
        Reason = reason;
        ReferenceType = referenceType;
        ReferenceId = referenceId;
        CreatedAt = DateTime.UtcNow;
    }
}
