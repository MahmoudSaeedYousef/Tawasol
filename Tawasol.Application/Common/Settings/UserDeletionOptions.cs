namespace Tawasol.Application.Common.Settings;

/// <summary>
/// الحذف النهائي للمستخدم بيمسح حالات وتبرعات وملفات، فمقفول افتراضياً.
/// أداة تنضيف للتطوير، والقسم في appsettings: DangerousOperations:UserDeletion
/// </summary>
public class UserDeletionOptions
{
    public const string SectionName = "DangerousOperations:UserDeletion";

    // الافتراضي: مقفول. التطوير بيفتحه من appsettings.Development.json
    public bool Enabled { get; set; } = false;
}
