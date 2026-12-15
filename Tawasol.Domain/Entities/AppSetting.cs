namespace Tawasol.Domain.Entities;

// إعداد محفوظ في الداتابيز، يتغيّر من لوحة الإدارة من غير ديبلوي.
// الجدول ده هو المكان الوحيد لإعدادات التشغيل: مفتاح/قيمة + نوع + مجموعة + وصف،
// ومين عدّله وامتى.
public class AppSetting
{
    public string Key { get; private set; } = string.Empty;
    public string Value { get; private set; } = string.Empty;

    // نوع القيمة: bool أو string. بيحدد إزاي الشاشة تعرضها وإزاي تتقرأ.
    public string Type { get; private set; } = AppSettingTypes.String;

    // المجموعة اللي الإعداد بيظهر تحتها في شاشة الإعدادات (تواصل / أسماء / تشغيل …)
    public string Group { get; private set; } = AppSettingGroups.General;

    // وصف قصير يظهر جنب الإعداد للي بيغيّره
    public string? Description { get; private set; }

    public DateTime UpdatedAt { get; private set; }
    public Guid? UpdatedBy { get; private set; }

    private AppSetting() { }

    public AppSetting(
        string key,
        string value,
        Guid? updatedBy = null,
        string type = AppSettingTypes.String,
        string group = AppSettingGroups.General,
        string? description = null)
    {
        Key = key;
        Value = value;
        Type = type;
        Group = group;
        Description = description;
        UpdatedBy = updatedBy;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Update(string value, Guid? updatedBy)
    {
        Value = value;
        UpdatedBy = updatedBy;
        UpdatedAt = DateTime.UtcNow;
    }
}
