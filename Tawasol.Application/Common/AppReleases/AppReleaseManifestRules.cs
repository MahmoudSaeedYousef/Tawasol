using System.Text.RegularExpressions;
using Tawasol.Domain.Entities;

namespace Tawasol.Application.Common.AppReleases;

// قواعد بيان إصدار منطقي وآمن. أي بيان مش منطقي يترفض قبل الحفظ،
// عشان التطبيق ما يوصلهوش قرار متناقض أصلًا (والتطبيق نفسه
// بيتجاهل المشوّه ويفضل شغال، fail-open).
public static partial class AppReleaseManifestRules
{
    // رابط التنزيل من نطاقنا بس، زي ما القرارات قالت: HTTPS على
    // نطاق واصل، لا روابط خارجية في بيان موقّع.
    public const string DownloadHost = "wasel.orderly365.top";
    public const long MaxFileSizeBytes = 500L * 1024 * 1024;

    private static readonly string[] KnownAbis =
        ["arm64-v8a", "armeabi-v7a", "x86_64", "universal"];

    public static string? Validate(AppReleaseManifestData data, string? reason, Guid actorId)
    {
        if (actorId == Guid.Empty)
            return "فاعل التغيير مش معروف.";
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length is < 3 or > 500)
            return "اكتب سبب التغيير من 3 لـ500 حرف، عشان يظهر في سجل التدقيق.";
        if (!AppReleaseChannels.IsKnown(data.Channel))
            return "قناة البيان لازم تكون stable أو internal.";
        if (!AppReleasePlatforms.IsKnown(data.Platform))
            return "منصة البيان لازم تكون android دلوقتي.";
        if (data.SchemaVersion != 1)
            return "إصدار مخطط البيان المدعوم هو 1 بس.";
        if (data.ManifestSeq < 1)
            return "الرقم التسلسلي للبيان لازم يكون 1 أو أكبر.";
        if (data.VersionCode < 1)
            return "رقم إصدار البيان لازم يكون 1 أو أكبر.";
        if (!VersionNameRegex().IsMatch(data.VersionName ?? string.Empty))
            return "اسم الإصدار لازم يكون أرقامًا بنقط، زي 1.0.1.";
        if (data.MinSupportedVersionCode < 1
            || data.MinSupportedVersionCode > data.VersionCode)
            return "الحد الأدنى المدعوم لازم يكون بين 1 ورقم إصدار البيان نفسه.";
        if (!AppReleaseUrgencies.IsKnown(data.Urgency))
            return "مستوى الإلحاح لازم يكون optional أو urgent أو forced.";
        if (data.RolloutPercent is < 0 or > 100)
            return "نسبة التدرج لازم تكون بين صفر و100.";
        if (data.FileSizeBytes <= 0 || data.FileSizeBytes > MaxFileSizeBytes)
            return "حجم ملف التحديث لازم يكون أكبر من صفر وفي حدود معقولة.";
        if (!IsSha256(data.Sha256) || !IsSha256(data.SigningCertSha256))
            return "بصمة الملف وبصمة شهادة التوقيع لازم يكونوا SHA-256 كاملة (64 خانة hex).";
        if (!IsOurHttpsUrl(data.DownloadUrl, allowWhatsApp: false))
            return $"رابط التنزيل لازم يكون HTTPS على {DownloadHost} بس.";
        if (data.SupportUrl is not null && !IsOurHttpsUrl(data.SupportUrl, allowWhatsApp: true))
            return "رابط المساعدة لازم يكون HTTPS على نطاق واصل أو wa.me.";
        if (string.IsNullOrWhiteSpace(data.ReleaseNotesAr)
            || data.ReleaseNotesAr.Length > 1000)
            return "اكتب ملاحظات الإصدار بالعربي في 1000 حرف أو أقل.";
        if (data.ReleaseNotesEn is { Length: > 1000 }
            || data.MessageAr is { Length: > 500 }
            || data.CriticalReasonAr is { Length: > 500 })
            return "نصوص البيان أطول من الحد المسموح.";
        if (data.MinAndroidApi is < 21 or > 100)
            return "أقل إصدار أندرويد لازم يكون بين 21 و100.";
        if (data.Abi is not null && !KnownAbis.Contains(data.Abi))
            return "معمارية الملف مش معروفة.";
        if (data.ExpiresAtUtc is { } expires && expires <= data.PublishedAtUtc)
            return "انتهاء البيان لازم يكون بعد وقت نشره.";
        if (data.PublishedAtUtc > DateTime.UtcNow.AddDays(7))
            return "وقت نشر البيان في المستقبل البعيد، راجعه.";

        // الإجبار وموعد تحوّله: تصنيف سبب من الأربع حالات بس، وسبب
        // مفهوم للمستخدم، وموعد معلن قبل أي إجبار.
        var forcing = data.Urgency == AppReleaseUrgencies.Forced
            || data.ForceFromUtc is not null;
        if (forcing && !AppReleaseForceReasons.IsKnown(data.ForceReasonCategory))
            return "الإجبار لازم يتصنف: security أو compatibility أو dataIntegrity أو legal.";
        if (!forcing && data.ForceReasonCategory is not null)
            return "تصنيف سبب الإجبار بيتحط مع الإجبار أو موعده بس.";
        if (data.Urgency == AppReleaseUrgencies.Optional && data.ForceFromUtc is not null)
            return "البيان الاختياري ما ينفعش يكون ليه موعد إجبار؛ خلّيه urgent.";
        if (data.Urgency == AppReleaseUrgencies.Forced
            && string.IsNullOrWhiteSpace(data.CriticalReasonAr))
            return "اكتب سبب الإجبار بكلام بسيط يظهر للمستخدم.";
        if (data.Urgency == AppReleaseUrgencies.Forced && data.RolloutPercent != 100)
            return "الإصدار الإجباري لازم يوصل للكل، نسبة تدرجه 100.";
        if (data.ForceFromUtc is { } forceFrom && forceFrom <= data.PublishedAtUtc)
            return "موعد الإجبار لازم يكون بعد نشر البيان، عشان فترة السماح تبقى معلنة.";
        // حد أدنى أعلى من أول نسخة معناه نسخ قديمة هتقف: ده إجبار
        // فعلي، فلازم يبقى مُلحًّا بموعد أو إجباريًا بسببه، مش اختياري صامت.
        if (data.MinSupportedVersionCode > 1
            && data.Urgency == AppReleaseUrgencies.Optional)
            return "حد أدنى أعلى من 1 لازم يبقى urgent بموعد معلن أو forced بسببه.";

        // معرّف المفتاح جزء من الحمولة الموقّعة، فبيتحط في المسودة
        // قبل التوقيع الخارجي؛ التوقيع نفسه ما ينفعش من غير معرّف.
        if (data.Signature is not null && data.KeyId is null)
            return "توقيع البيان لازم يكون معاه معرّف المفتاح اللي وقّع.";
        if (data.Signature is not null && !IsEd25519Signature(data.Signature))
            return "توقيع البيان لازم يكون Ed25519 بصيغة base64 كاملة.";
        if (data.KeyId is not null && !KeyIdRegex().IsMatch(data.KeyId))
            return "معرّف مفتاح التوقيع حروف وأرقام ونقط وشرط بس، لحد 64 خانة.";

        return null;
    }

    public static string? ValidateOperations(
        AppReleaseManifest manifest, int? effectiveRolloutPercent,
        string? reason, Guid actorId,
        string? urgency = null, DateTime? forceFromUtc = null)
    {
        if (actorId == Guid.Empty)
            return "فاعل التغيير مش معروف.";
        // رفع درجة الإلزام التشغيلية لإجباري من قيمة أقل قرار
        // الحكيم بسبب مكتوب (قرار محمود 2026-12-20): بلا سبب
        // يترفض، حتى لو باقي التحديث سليم.
        var raisingToForced = urgency == AppReleaseUrgencies.Forced
            && AppReleaseUrgencies.Rank(manifest.OperationalUrgency)
                < AppReleaseUrgencies.Rank(AppReleaseUrgencies.Forced);
        if (raisingToForced && string.IsNullOrWhiteSpace(reason))
            return "رفع درجة الإلزام لإجباري لازم يكون بسبب مكتوب يظهر في سجل التغييرات.";
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length is < 3 or > 500)
            return "اكتب سبب التغيير من 3 لـ500 حرف، عشان يظهر في سجل التدقيق.";
        if (effectiveRolloutPercent is < 0 or > 100)
            return "نسبة التدرج الفعّالة لازم تكون بين صفر و100.";
        // القيد التشغيلي يقلّل بس: ما يقدرش يتجاوز السقف الموقّع.
        if (effectiveRolloutPercent is { } effective
            && effective > manifest.RolloutPercent)
            return "التدرج الفعّال ما يقدرش يتجاوز سقف البيان الموقّع.";
        // درجة إلزام تشغيلية: null معناها بلا تغيير، وأي قيمة
        // تانية لازم تكون من الدرجات الثلاث المعروفة.
        if (urgency is not null && !AppReleaseUrgencies.IsKnown(urgency))
            return "درجة الإلزام لازم تكون optional أو urgent أو forced.";
        // زي البيان الموقّع: الاختياري ما لوش موعد إجبار.
        if (urgency == AppReleaseUrgencies.Optional && forceFromUtc is not null)
            return "الدرجة الاختيارية ما ينفعش يكون ليها موعد إجبار؛ خلّيها urgent.";
        // مهلة لوحدها من غير درجة بتحدّث مهلة الدرجة التشغيلية
        // الحالية، فما تنفعش لو مفيش درجة مُلحّة أو إجبارية أصلًا.
        if (urgency is null && forceFromUtc is not null
            && AppReleaseUrgencies.Rank(manifest.OperationalUrgency)
                < AppReleaseUrgencies.Rank(AppReleaseUrgencies.Urgent))
            return "موعد الإجبار بيتحط مع درجة urgent أو forced.";
        return null;
    }

    private static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(c =>
            c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool IsEd25519Signature(string value)
    {
        try
        {
            return Convert.FromBase64String(value).Length == 64;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static bool IsOurHttpsUrl(string? value, bool allowWhatsApp)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
            return false;
        if (uri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(uri.UserInfo)
            || uri.Port != 443)
            return false;
        return uri.Host.Equals(DownloadHost, StringComparison.OrdinalIgnoreCase)
            || (allowWhatsApp
                && uri.Host.Equals("wa.me", StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex(@"\A[0-9]+(\.[0-9]+){1,3}([+-][0-9A-Za-z.-]+)?\z")]
    private static partial Regex VersionNameRegex();

    [GeneratedRegex(@"\A[A-Za-z0-9._-]{1,64}\z")]
    private static partial Regex KeyIdRegex();
}
