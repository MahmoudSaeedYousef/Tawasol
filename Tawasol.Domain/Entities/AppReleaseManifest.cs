namespace Tawasol.Domain.Entities;

// قنوات ومنصات بيان إصدار التطبيق. القيم نصوص ثابتة لأنها جزء من
// البيان الموقّع نفسه، وتغييرها يكسر أي توقيع قديم.
public static class AppReleaseChannels
{
    public const string Stable = "stable";
    public const string Internal = "internal";
    public static bool IsKnown(string? value) => value is Stable or Internal;
}

public static class AppReleasePlatforms
{
    // اليوم أندرويد فقط (توزيع APK مباشر). البنية تستوعب منصة تانية
    // لاحقًا من غير تغيير شكل الجدول، لكن لا نقبلها قبل ما يبقى ليها
    // منفّذ تثبيت فعلي.
    public const string Android = "android";
    public static bool IsKnown(string? value) => value is Android;
}

// مستويات الإلحاح الثلاثة المعتمدة: اختياري، مُلحّ بموعد معلن، إجباري.
public static class AppReleaseUrgencies
{
    public const string Optional = "optional";
    public const string Urgent = "urgent";
    public const string Forced = "forced";
    public static bool IsKnown(string? value) => value is Optional or Urgent or Forced;

    // ترتيب الدرجات للمقارنة: اختياري أقل من مُلحّ أقل من إجباري،
    // وغياب درجة تشغيلية (null) أقل من الكل فلا يغيّر الموقّعة.
    public static int Rank(string? value) => value switch
    {
        Optional => 0,
        Urgent => 1,
        Forced => 2,
        _ => -1
    };
}

// الإجبار مسموح في أربع حالات بس وبقرار محمود وقتها. التصنيف جزء من
// البيان الموقّع عشان سبب الإجبار ما يتغيّرش من السيرفر بعد التوقيع.
public static class AppReleaseForceReasons
{
    public const string Security = "security";
    public const string Compatibility = "compatibility";
    public const string DataIntegrity = "dataIntegrity";
    public const string Legal = "legal";
    public static bool IsKnown(string? value) =>
        value is Security or Compatibility or DataIntegrity or Legal;
}

// بيان إصدار واحد لكل قناة/منصة: قرار التحديث اللي التطبيق بيقراه.
// الحقول الموقّعة (كل حاجة ما عدا Paused وEffectiveRolloutPercent)
// توقيعها Ed25519 بمفتاح خاص خارج السيرفر عند محمود/CI، والباك إند
// مجرد ناقل: اختراقه ما يقدرش يفرض إصدارًا أو رابطًا أو بصمة جديدة.
// Paused والتدرج الفعّال قيود تشغيلية على السيرفر تقدر تقلّل العرض
// بس (إيقاف فوري أو نسبة أقل من السقف الموقّع) ولا تقدر توسّعه.
// درجة الإلزام التشغيلية (قرار محمود 2026-12-20، الحل الوسط) بره
// التوقيع برضه، بس دي الوحيدة اللي تقدر ترفع الإلزام فوق الموقّع
// بقرار الحكيم من الإدارة بسبب مكتوب وتأكيد وبتتسجل في سجل
// التغييرات، والإيقاف المؤقت يفضل زر الطوارئ اللي يلغي أي إجبار
// فورًا. الدرجة الفعالة اللي التطبيق يتصرف على أساسها هي الأعلى
// بين الموقّعة والتشغيلية، فالتشغيلية ما تقدرش تخفّض إجبارًا موقّعًا.
public class AppReleaseManifest
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Channel { get; private set; } = string.Empty;
    public string Platform { get; private set; } = string.Empty;
    public int SchemaVersion { get; private set; } = 1;

    // رقم تسلسلي متزايد دائمًا لمنع إعادة بيان قديم على التطبيق.
    public long ManifestSeq { get; private set; }
    public int VersionCode { get; private set; }
    public string VersionName { get; private set; } = string.Empty;
    public int MinSupportedVersionCode { get; private set; }
    public string Urgency { get; private set; } = AppReleaseUrgencies.Optional;
    public DateTime? ForceFromUtc { get; private set; }
    public string? ForceReasonCategory { get; private set; }
    public string DownloadUrl { get; private set; } = string.Empty;
    public long FileSizeBytes { get; private set; }
    public string Sha256 { get; private set; } = string.Empty;
    public string SigningCertSha256 { get; private set; } = string.Empty;
    public DateTime PublishedAtUtc { get; private set; }
    public string ReleaseNotesAr { get; private set; } = string.Empty;
    public string? ReleaseNotesEn { get; private set; }

    // سقف التدرج الموقّع. الفعّال على السيرفر لا يتجاوزه أبدًا.
    public int RolloutPercent { get; private set; }
    public string? MessageAr { get; private set; }
    public string? CriticalReasonAr { get; private set; }
    public string? SupportUrl { get; private set; }
    public int? MinAndroidApi { get; private set; }
    public string? Abi { get; private set; }
    public DateTime? ExpiresAtUtc { get; private set; }

    // توقيع Ed25519 (base64) على الحمولة القانونية، ومعرّف المفتاح
    // لتدويره لاحقًا. البيان بلا توقيع مسودة إدارة ولا يُنشر عامًا.
    public string? Signature { get; private set; }
    public string? KeyId { get; private set; }

    // قيود تشغيلية غير موقّعة، تقلّل العرض فقط.
    public bool Paused { get; private set; }
    public int? EffectiveRolloutPercent { get; private set; }

    // درجة إلزام تشغيلية يضبطها الحكيم من الإدارة، بره التوقيع.
    // null معناها مفيش تجاوز تشغيلي والدرجة الموقّعة هي الفعالة.
    public string? OperationalUrgency { get; private set; }
    public DateTime? OperationalForceFromUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; } = DateTime.UtcNow;
    public Guid? UpdatedBy { get; private set; }

    public bool IsSigned => !string.IsNullOrWhiteSpace(Signature)
        && !string.IsNullOrWhiteSpace(KeyId);

    public int EffectiveRollout => Math.Min(
        RolloutPercent, EffectiveRolloutPercent ?? RolloutPercent);

    // الدرجة الفعالة: الأعلى بين الموقّعة والتشغيلية.
    public string EffectiveUrgency =>
        AppReleaseUrgencies.Rank(OperationalUrgency)
            > AppReleaseUrgencies.Rank(Urgency)
            ? OperationalUrgency!
            : Urgency;

    // مهلة الإجبار الفعالة: مهلة الدرجة الأعلى، وعند تساوي
    // الدرجتين الأقرب تاريخًا لو الاتنين موجودين، والموجودة لو
    // واحدة بس، وnull لو مفيش مهلة أصلًا (إجبار فوري أو اختياري).
    public DateTime? EffectiveForceFromUtc
    {
        get
        {
            var signedRank = AppReleaseUrgencies.Rank(Urgency);
            var operationalRank = AppReleaseUrgencies.Rank(OperationalUrgency);
            if (operationalRank > signedRank)
                return OperationalForceFromUtc;
            if (signedRank > operationalRank)
                return ForceFromUtc;
            if (ForceFromUtc is null)
                return OperationalForceFromUtc;
            if (OperationalForceFromUtc is null)
                return ForceFromUtc;
            return ForceFromUtc.Value <= OperationalForceFromUtc.Value
                ? ForceFromUtc
                : OperationalForceFromUtc;
        }
    }

    private AppReleaseManifest() { }

    public AppReleaseManifest(AppReleaseManifestData data, Guid? updatedBy)
    {
        Apply(data, updatedBy);
    }

    public void Replace(AppReleaseManifestData data, Guid? updatedBy) =>
        Apply(data, updatedBy);

    // إيقاف/استئناف وتدرج فعّال ودرجة إلزام تشغيلية: لا يغيّر أي
    // حقل موقّع ولا الرقم التسلسلي، فالتوقيع يفضل صالحًا والإيقاف
    // يشتغل فورًا. urgency بـnull معناها الدرجة التشغيلية زي ما
    // هي (ومهلتها معاها، إلا لو وصلت مهلة جديدة لوحدها فتتحدّث
    // مهلة الدرجة الحالية)؛ ولو الدرجة وصلت فمهلتها هي اللي وصلت
    // معاها، وnull معاها معناها بلا مهلة.
    public void SetOperations(
        bool paused, int? effectiveRolloutPercent, Guid? updatedBy,
        string? urgency = null, DateTime? forceFromUtc = null)
    {
        Paused = paused;
        EffectiveRolloutPercent = effectiveRolloutPercent;
        if (urgency is not null)
        {
            OperationalUrgency = urgency;
            OperationalForceFromUtc = forceFromUtc;
        }
        else if (forceFromUtc is not null)
        {
            OperationalForceFromUtc = forceFromUtc;
        }
        UpdatedBy = updatedBy;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    private void Apply(AppReleaseManifestData data, Guid? updatedBy)
    {
        // توقيع نفس المسودة بنفس الرقم التسلسلي ما يمسحش درجة
        // إلزام تشغيلية الحكيم ضبطها قبل التوقيع؛ أي بيان جديد
        // برقم أكبر يبدأ من درجته الموقّعة بس.
        var sameManifest = ManifestSeq == data.ManifestSeq
            && Channel == data.Channel && Platform == data.Platform;
        Channel = data.Channel;
        Platform = data.Platform;
        SchemaVersion = data.SchemaVersion;
        ManifestSeq = data.ManifestSeq;
        VersionCode = data.VersionCode;
        VersionName = data.VersionName;
        MinSupportedVersionCode = data.MinSupportedVersionCode;
        Urgency = data.Urgency;
        ForceFromUtc = data.ForceFromUtc;
        ForceReasonCategory = data.ForceReasonCategory;
        DownloadUrl = data.DownloadUrl;
        FileSizeBytes = data.FileSizeBytes;
        Sha256 = data.Sha256;
        SigningCertSha256 = data.SigningCertSha256;
        PublishedAtUtc = data.PublishedAtUtc;
        ReleaseNotesAr = data.ReleaseNotesAr;
        ReleaseNotesEn = data.ReleaseNotesEn;
        RolloutPercent = data.RolloutPercent;
        MessageAr = data.MessageAr;
        CriticalReasonAr = data.CriticalReasonAr;
        SupportUrl = data.SupportUrl;
        MinAndroidApi = data.MinAndroidApi;
        Abi = data.Abi;
        ExpiresAtUtc = data.ExpiresAtUtc;
        Signature = data.Signature;
        KeyId = data.KeyId;
        Paused = data.Paused;
        // بيان جديد يبدأ بسقفه الموقّع، وقيد التدرج بتاع البيان
        // اللي قبله ما يتنقلش له، ودرجة إلزامه التشغيلية كمان:
        // تجاوز اتقرر لبيان قديم ما يفرضش نفسه على بيان جديد،
        // ودرجة البيان الجديد الموقّعة هي اللي تحكم لحد ما الحكيم
        // يقرر غير كده من الإدارة.
        EffectiveRolloutPercent = null;
        if (!sameManifest)
        {
            OperationalUrgency = null;
            OperationalForceFromUtc = null;
        }
        UpdatedBy = updatedBy;
        UpdatedAtUtc = DateTime.UtcNow;
    }
}

// بيانات بيان كاملة كما تصل من الإدارة بعد التطبيع والتحقق.
public readonly record struct AppReleaseManifestData(
    string Channel,
    string Platform,
    int SchemaVersion,
    long ManifestSeq,
    int VersionCode,
    string VersionName,
    int MinSupportedVersionCode,
    string Urgency,
    DateTime? ForceFromUtc,
    string? ForceReasonCategory,
    string DownloadUrl,
    long FileSizeBytes,
    string Sha256,
    string SigningCertSha256,
    DateTime PublishedAtUtc,
    string ReleaseNotesAr,
    string? ReleaseNotesEn,
    int RolloutPercent,
    string? MessageAr,
    string? CriticalReasonAr,
    string? SupportUrl,
    int? MinAndroidApi,
    string? Abi,
    DateTime? ExpiresAtUtc,
    string? Signature,
    string? KeyId,
    bool Paused);
