using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Tawasol.Domain.Entities;

namespace Tawasol.Application.Common.AppReleases;

// الحمولة القانونية اللي توقيع Ed25519 بيتم عليها: JSON واحد بترتيب
// حقول ثابت وتواريخ UTC بصيغة واحدة وnull صريحة، عشان الموقّع بره
// السيرفر (محمود/CI) والتطبيق يوصلوا لنفس البايتات بالضبط.
// Paused والتدرج الفعّال بره الحمولة عمدًا: قيود تشغيلية تقلّل
// العرض بس، وتغييرها لا يكسر التوقيع ولا يحتاج مفتاحًا.
public static class AppReleaseManifestCanonical
{
    public static string Build(AppReleaseManifest manifest) => Build(
        manifest.Channel, manifest.Platform, manifest.SchemaVersion,
        manifest.ManifestSeq, manifest.VersionCode, manifest.VersionName,
        manifest.MinSupportedVersionCode, manifest.Urgency,
        manifest.ForceFromUtc, manifest.ForceReasonCategory,
        manifest.DownloadUrl, manifest.FileSizeBytes, manifest.Sha256,
        manifest.SigningCertSha256, manifest.PublishedAtUtc,
        manifest.ReleaseNotesAr, manifest.ReleaseNotesEn,
        manifest.RolloutPercent, manifest.MessageAr,
        manifest.CriticalReasonAr, manifest.SupportUrl,
        manifest.MinAndroidApi, manifest.Abi, manifest.ExpiresAtUtc,
        manifest.KeyId);

    public static string Build(AppReleaseManifestData data) => Build(
        data.Channel, data.Platform, data.SchemaVersion, data.ManifestSeq,
        data.VersionCode, data.VersionName, data.MinSupportedVersionCode,
        data.Urgency, data.ForceFromUtc, data.ForceReasonCategory,
        data.DownloadUrl, data.FileSizeBytes, data.Sha256,
        data.SigningCertSha256, data.PublishedAtUtc, data.ReleaseNotesAr,
        data.ReleaseNotesEn, data.RolloutPercent, data.MessageAr,
        data.CriticalReasonAr, data.SupportUrl, data.MinAndroidApi,
        data.Abi, data.ExpiresAtUtc, data.KeyId);

    private static string Build(
        string channel, string platform, int schemaVersion, long manifestSeq,
        int versionCode, string versionName, int minSupportedVersionCode,
        string urgency, DateTime? forceFromUtc, string? forceReasonCategory,
        string downloadUrl, long fileSizeBytes, string sha256,
        string signingCertSha256, DateTime publishedAtUtc,
        string releaseNotesAr, string? releaseNotesEn, int rolloutPercent,
        string? messageAr, string? criticalReasonAr, string? supportUrl,
        int? minAndroidApi, string? abi, DateTime? expiresAtUtc, string? keyId)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("abi", abi);
            writer.WriteString("channel", channel);
            writer.WriteString("criticalReasonAr", criticalReasonAr);
            writer.WriteString("downloadUrl", downloadUrl);
            WriteDate(writer, "expiresAtUtc", expiresAtUtc);
            writer.WriteNumber("fileSizeBytes", fileSizeBytes);
            WriteDate(writer, "forceFromUtc", forceFromUtc);
            writer.WriteString("forceReasonCategory", forceReasonCategory);
            writer.WriteString("keyId", keyId);
            writer.WriteNumber("manifestSeq", manifestSeq);
            writer.WriteString("messageAr", messageAr);
            WriteNumber(writer, "minAndroidApi", minAndroidApi);
            writer.WriteNumber("minSupportedVersionCode", minSupportedVersionCode);
            writer.WriteString("platform", platform);
            WriteDate(writer, "publishedAtUtc", publishedAtUtc);
            writer.WriteString("releaseNotesAr", releaseNotesAr);
            writer.WriteString("releaseNotesEn", releaseNotesEn);
            writer.WriteNumber("rolloutPercent", rolloutPercent);
            writer.WriteNumber("schemaVersion", schemaVersion);
            writer.WriteString("sha256", sha256);
            writer.WriteString("signingCertSha256", signingCertSha256);
            writer.WriteString("supportUrl", supportUrl);
            writer.WriteString("urgency", urgency);
            writer.WriteNumber("versionCode", versionCode);
            writer.WriteString("versionName", versionName);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // ETag قوي للرد العام: الحمولة الموقّعة والتوقيع والقيود
    // التشغيلية، فأي إيقاف أو تغيير تدرج أو درجة إلزام تشغيلية
    // يغيّره فورًا ويوصل عند الفحص اللي بعده بدل 304 قديمة.
    public static string ComputeETag(AppReleaseManifest manifest)
    {
        var material = string.Join("\n",
            Build(manifest),
            manifest.Signature ?? string.Empty,
            manifest.Paused ? "paused=1" : "paused=0",
            "effectiveRollout=" + manifest.EffectiveRollout.ToString(CultureInfo.InvariantCulture),
            "operationalUrgency=" + (manifest.OperationalUrgency ?? string.Empty),
            "operationalForceFromUtc=" + (manifest.OperationalForceFromUtc is { } forceFrom
                ? FormatUtc(forceFrom)
                : string.Empty));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(material));
        return "\"" + Convert.ToHexString(hash).ToLowerInvariant() + "\"";
    }

    private static void WriteDate(Utf8JsonWriter writer, string name, DateTime? value)
    {
        if (value is null)
            writer.WriteNull(name);
        else
            writer.WriteString(name, FormatUtc(value.Value));
    }

    private static void WriteNumber(Utf8JsonWriter writer, string name, int? value)
    {
        if (value is null)
            writer.WriteNull(name);
        else
            writer.WriteNumber(name, value.Value);
    }

    public static string FormatUtc(DateTime value) =>
        DateTime.SpecifyKind(value, DateTimeKind.Utc)
            .ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
}
