namespace Tawasol.Application.DTOs.CaseReports;

// رد استقبال البلاغ: تأكيد بس، من غير id ولا كود متابعة —
// البلاغ مش حالة ومفيش متابعة له من اللي بلّغ.
public record SubmitCaseReportResponseDto(bool Received);

// بلاغ زي ما الحكيم بيشوفه في قايمته (هو بس): كل حقول الفورم
// + الحالة ووقت الوصول وتنبيه التكرار المحتمل. هاش عنوان
// الشبكة مش بيطلع هنا ولا في أي رد.
public record CaseReportDto(
    Guid Id,
    string FamilyName,
    string ContactPhone,
    string Area,
    string NeedSummary,
    bool FamilyConsent,
    string Status,
    DateTime CreatedAt,
    bool IsPossibleDuplicate);

// عدّاد البلاغات الجديدة جوه التطبيق عند الحكيم
public record CaseReportNewCountDto(int Count);

// حالة مفتاح استقبال البلاغات عند الحكيم
public record CaseReportsSettingsDto(bool CaseReportsEnabled);
