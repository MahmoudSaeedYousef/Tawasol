namespace Tawasol.Domain.Entities;

// إعداد محفوظ في الداتابيز، يتغيّر من لوحة الإدارة من غير ديبلوي
public class AppSetting
{
    public string Key { get; private set; } = string.Empty;
    public string Value { get; private set; } = string.Empty;
    public DateTime UpdatedAt { get; private set; }
    public Guid? UpdatedBy { get; private set; }

    private AppSetting() { }

    public AppSetting(string key, string value, Guid? updatedBy = null)
    {
        Key = key;
        Value = value;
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
