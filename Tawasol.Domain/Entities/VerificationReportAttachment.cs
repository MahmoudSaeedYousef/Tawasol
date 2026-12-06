namespace Tawasol.Domain.Entities;

public class VerificationReportAttachment
{
    public Guid Id { get; private set; }
    public Guid VerificationReportId { get; private set; }
    public string FilePath { get; private set; }

    private VerificationReportAttachment() { } // للـ EF Core

    public VerificationReportAttachment(Guid verificationReportId, string filePath)
    {
        Id = Guid.NewGuid();
        VerificationReportId = verificationReportId;
        FilePath = filePath;
    }
}