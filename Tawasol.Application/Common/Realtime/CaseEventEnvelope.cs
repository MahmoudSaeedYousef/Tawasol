namespace Tawasol.Application.Common.Realtime;

// غلاف موحّد لكل حدث realtime. العميل بيفرّق بـ EventType، و Version بتسمح بتغيير شكل Data لاحقاً بدون كسر.
public record CaseEventEnvelope(
    string EventType,
    Guid? CaseId,
    DateTime OccurredAt,
    int Version,
    object Data);

// أسماء المجموعات في مكان واحد: case:{id} / role:{name} / user:{id} / stats
public static class RealtimeGroups
{
    public const string Stats = "stats";

    public static string Case(Guid caseId) => $"case:{caseId}";
    public static string Role(string role) => $"role:{role}";
    public static string User(Guid userId) => $"user:{userId}";
}
