namespace Tawasol.Application.Common.Settings;

/// <summary>
/// الحذف النهائي للحالة بيمسح فلوس مسجلة وملفات، فمقفول افتراضياً.
/// القسم في appsettings: DangerousOperations:CaseDeletion
/// </summary>
public class CaseDeletionOptions
{
    public const string SectionName = "DangerousOperations:CaseDeletion";

    // الافتراضي: مقفول. التطوير بيفتحه من appsettings.Development.json
    public bool Enabled { get; set; } = false;
}
