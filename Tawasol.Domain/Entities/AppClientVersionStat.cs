namespace Tawasol.Domain.Entities;

// عدّ مجهول لنسخ التطبيق اللي فحصت البيان، مجمّع باليوم ورقم
// الإصدار بس. مفيش معرّف مستخدم أو جهاز أو عنوان أو أي بيانات
// شخصية: التجميع ده هو اللي بيقول مين لسه على نسخة قديمة قبل أي
// قرار حد أدنى أو إجبار.
public class AppClientVersionStat
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Channel { get; private set; } = string.Empty;
    public string Platform { get; private set; } = string.Empty;
    public int VersionCode { get; private set; }

    // يوم الفحص بتوقيت UTC (منتصف الليل).
    public DateTime DayUtc { get; private set; }
    public long CheckCount { get; private set; }
    public DateTime LastSeenAtUtc { get; private set; }

    private AppClientVersionStat() { }

    public AppClientVersionStat(
        string channel, string platform, int versionCode, DateTime dayUtc, DateTime seenAtUtc)
    {
        Channel = channel;
        Platform = platform;
        VersionCode = versionCode;
        DayUtc = dayUtc;
        CheckCount = 1;
        LastSeenAtUtc = seenAtUtc;
    }

    public void RecordCheck(DateTime seenAtUtc)
    {
        CheckCount++;
        LastSeenAtUtc = seenAtUtc;
    }
}
