namespace Tawasol.Application.Common.Settings;

/// <summary>
/// إعدادات سجل الأخطاء (Serilog إلى جدول Logs في نفس قاعدة البيانات).
/// القسم في appsettings: ErrorLog
/// </summary>
public class ErrorLogOptions
{
    public const string SectionName = "ErrorLog";

    // تشغيل/تعطيل الكتابة في قاعدة البيانات. الافتراضي: true
    public bool Enabled { get; set; } = true;

    // اسم جدول اللوج. الافتراضي: Logs
    public string TableName { get; set; } = "Logs";

    // تسجيل ردود 4xx اللي مش وراها استثناء (401/403/404/429). الافتراضي: false عشان الجدول يفضل صغير
    public bool LogClientErrors { get; set; } = false;

    // مسح الأقدم من كذا يوم. الافتراضي: 90
    public int RetentionDays { get; set; } = 90;

    // حد أقصى لعدد الصفوف؛ لو اتعدى بيتشال الأقدم. الافتراضي: 50000
    public int MaxRows { get; set; } = 50000;

    // عدد الصفوف في دفعة المسح الواحدة. الافتراضي: 5000
    public int BatchSize { get; set; } = 5000;
}
