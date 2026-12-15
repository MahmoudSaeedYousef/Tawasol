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
    // كل اتصال، مسجّل أو زائر: الأحداث العامة الآمنة بس (نشر حالة منشورة
    // وإحصائيات عامة)، من غير أي بيانات حساسة أو غير منشورة.
    public const string Public = "public";
    // كل اتصال مسجّل دخول: أحداث المسجّلين بس.
    public const string Authenticated = "authenticated";

    public static string Case(Guid caseId) => $"case:{caseId}";
    // زائر بيتابع حالة منشورة: نسخ منقّاة بس، بعيد عن مجموعة الحالة
    // اللي فيها أحداث تقارير وبحث وبيانات داخلية.
    public static string PublicCase(Guid caseId) => $"public-case:{caseId}";
    public static string Role(string role) => $"role:{role}";
    public static string User(Guid userId) => $"user:{userId}";
    // متابع تبرع واحد بالكود المرجعي: الانضمام بالكود نفسه بعد تحقق السيرفر
    public static string Donation(Guid donationId) => $"donation:{donationId}";
}
