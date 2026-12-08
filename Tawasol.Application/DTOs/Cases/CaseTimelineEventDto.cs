namespace Tawasol.Application.DTOs.Cases;

// حدث واحد في سجل الحالة زي ما بيتبعت للعميل.
// ActorName بيتجاب من جدول المستخدمين وقت القراءة، فمش متخزّن ومش بيتأثر لو الاسم اتغيّر.
public record CaseTimelineEventDto(
    Guid Id,
    DateTime OccurredAt,
    string EventType,
    Guid? ActorId,
    string? ActorName,
    string? ActorRole,
    string? FromStatus,
    string? ToStatus,
    string? EntityType,
    Guid? EntityId,
    string Summary,
    string? Data);
