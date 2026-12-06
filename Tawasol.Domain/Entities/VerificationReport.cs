using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Http;
using Tawasol.Domain.Exceptions;

namespace Tawasol.Domain.Entities;

public class VerificationReport
{
    public Guid Id { get; private set; }
    public Guid CaseId { get; private set; }
    public Guid ResearcherId { get; private set; }
    public string FieldNotes { get; private set; }
    public bool IsUrgent { get; private set; }
    public DateTime CreatedAt { get; private set; }
    
    private readonly List<VerificationReportAttachment> _attachments = [];
    public IReadOnlyCollection<VerificationReportAttachment> Attachments => _attachments.AsReadOnly();

    private VerificationReport() { }

    public VerificationReport(Guid caseId, Guid researcherId, string fieldNotes, bool isUrgent)
    { 
        Id = Guid.NewGuid();
        CaseId = caseId;
        ResearcherId = researcherId;
        FieldNotes = fieldNotes;
        IsUrgent = isUrgent;
        CreatedAt = DateTime.UtcNow;
    }
    public void AddAttachment(string filePath)
    {
        if (_attachments.Count >= 3)
            throw new DomainException("لا يمكن إضافة أكثر من 3 صور للتقرير الميداني.");
            
        _attachments.Add(new VerificationReportAttachment(Id, filePath));
    }
}
