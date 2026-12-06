using System.Text.Json;
using FirebaseAdmin;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Configuration;

namespace Tawasol.Infrastructure.Services;

// نقطة واحدة لتهيئة Firebase Admin (يستخدمها التحقق من رقم الهاتف وإشعارات FCM).
// القيم كلها من الإعدادات أو متغيرات البيئة، ولا يُحفظ أي سر في المستودع:
//   Firebase:ProjectId                    (متغير البيئة Firebase__ProjectId)
//   Firebase:ServiceAccountPath           (متغير البيئة Firebase__ServiceAccountPath) مسار ملف JSON خارج المستودع
//   Firebase:ServiceAccountJson           (متغير البيئة Firebase__ServiceAccountJson) محتوى JSON نفسه بدل المسار
//   Firebase:RequireRegisterVerification  (الافتراضي true)
public static class FirebaseSetup
{
    public static bool IsRequired(IConfiguration configuration) =>
        configuration.GetValue("Firebase:RequireRegisterVerification", true);

    public static void Initialize(IConfiguration configuration)
    {
        var required = IsRequired(configuration);
        var projectId = configuration["Firebase:ProjectId"];
        var path = configuration["Firebase:ServiceAccountPath"];
        var json = configuration["Firebase:ServiceAccountJson"];

        var hasProject = !string.IsNullOrWhiteSpace(projectId);
        var hasJson = !string.IsNullOrWhiteSpace(json);
        var hasPath = !string.IsNullOrWhiteSpace(path);

        var problems = new List<string>();
        if (required)
        {
            if (!hasProject)
                problems.Add("Firebase:ProjectId غير مضبوط (متغير البيئة Firebase__ProjectId)");
            if (!hasJson && !hasPath)
                problems.Add("بيانات حساب الخدمة غير مضبوطة: اضبط Firebase:ServiceAccountPath (مسار ملف JSON) أو Firebase:ServiceAccountJson (محتوى الملف)");
        }
        if (!hasJson && hasPath && !File.Exists(path))
            problems.Add($"ملف حساب الخدمة غير موجود في المسار: {path}");

        if (problems.Count > 0)
        {
            // لو التحقق غير مطلوب والمسار خاطئ فقط، نتجاوز بدون إيقاف التطبيق (FCM يبقى معطلاً)
            if (required)
                throw new InvalidOperationException("إعدادات Firebase ناقصة: " + string.Join("؛ ", problems));
            return;
        }

        if (!hasJson && !hasPath) return; // غير مطلوب وغير مضبوط: لا شيء للتهيئة
        if (FirebaseApp.DefaultInstance != null) return;

        var credentialJson = hasJson ? json! : File.ReadAllText(path!);

        // نتأكد أن حساب الخدمة تابع لنفس المشروع المضبوط، فخطأ في الاقتران يظهر عند التشغيل لا عند أول مستخدم
        try
        {
            using var doc = JsonDocument.Parse(credentialJson);
            if (hasProject && doc.RootElement.TryGetProperty("project_id", out var pid)
                && !string.Equals(pid.GetString(), projectId, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "Firebase:ProjectId لا يطابق project_id داخل ملف حساب الخدمة. تأكد أنهما من نفس المشروع.");
            }
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("بيانات حساب الخدمة في Firebase ليست JSON صالحاً.");
        }

        var options = new AppOptions { Credential = GoogleCredential.FromJson(credentialJson) };
        if (hasProject) options.ProjectId = projectId;
        FirebaseApp.Create(options);
    }
}
