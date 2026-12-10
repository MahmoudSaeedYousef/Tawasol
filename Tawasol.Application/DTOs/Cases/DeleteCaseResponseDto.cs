namespace Tawasol.Application.DTOs.Cases;

// ملخص الحذف النهائي: عدد الصفوف اللي اتشالت من كل جدول، وعدد الملفات.
public class DeleteCaseResponseDto
{
    public Guid CaseId { get; set; }
    public int Donations { get; set; }
    public int InKindPledges { get; set; }
    public int Items { get; set; }
    public int Attachments { get; set; }
    public int VerificationReports { get; set; }
    public int VerificationReportAttachments { get; set; }
    public int TimelineEvents { get; set; }
    public int Notifications { get; set; }
    public int FilesDeleted { get; set; }
    public int FilesQueuedForRetry { get; set; }
}
