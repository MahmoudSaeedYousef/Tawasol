namespace Tawasol.Domain.Entities;

public static class AppReleaseManifestChangeActions
{
    public const string Created = "Created";
    public const string Replaced = "Replaced";
    public const string Signed = "Signed";
    public const string OperationsUpdated = "OperationsUpdated";
}

// سجل تدقيق بيان الإصدار: كل إنشاء/استبدال/توقيع/إيقاف/تدرج بيتسجل
// بمين عمله وامتى وليه، وبالحالة قبل وبعد كاملة (JSON)، في نفس حفظ
// التغيير نفسه. مفيش تغيير في قرار تحديث من غير أثر يتراجع.
public class AppReleaseManifestChangeLog
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid ManifestId { get; private set; }
    public string Channel { get; private set; } = string.Empty;
    public string Platform { get; private set; } = string.Empty;
    public string Action { get; private set; } = string.Empty;
    public Guid ActorId { get; private set; }
    public DateTime ChangedAtUtc { get; private set; } = DateTime.UtcNow;
    public string Reason { get; private set; } = string.Empty;
    public string? BeforeJson { get; private set; }
    public string AfterJson { get; private set; } = string.Empty;

    private AppReleaseManifestChangeLog() { }

    public AppReleaseManifestChangeLog(
        AppReleaseManifest manifest, string action, Guid actorId,
        string reason, string? beforeJson, string afterJson)
    {
        ManifestId = manifest.Id;
        Channel = manifest.Channel;
        Platform = manifest.Platform;
        Action = action;
        ActorId = actorId;
        Reason = reason;
        BeforeJson = beforeJson;
        AfterJson = afterJson;
        ChangedAtUtc = DateTime.UtcNow;
    }
}
