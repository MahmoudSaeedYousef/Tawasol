using System.Text.Json;
using FirebaseAdmin;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Configuration;

namespace Tawasol.Infrastructure.Services;

// نقطة واحدة لتهيئة Firebase Admin لإشعارات FCM بس. التحقق برقم
// الهاتف (OTP) اتلغى نهائيًا بقرار محمود 2026-12-19، فمفيش علم
// بيفرض Firebase على التسجيل: غياب الإعدادات بيوقف الـpush بس
// ومش بيوقف التطبيق.
// القيم كلها من الإعدادات أو متغيرات البيئة، ولا يُحفظ أي سر في المستودع:
//   Firebase:ProjectId                    (متغير البيئة Firebase__ProjectId)
//   Firebase:ServiceAccountPath           (متغير البيئة Firebase__ServiceAccountPath) مسار ملف JSON خارج المستودع
//   Firebase:ServiceAccountJson           (متغير البيئة Firebase__ServiceAccountJson) محتوى JSON نفسه بدل المسار
public static class FirebaseSetup
{
    public static void Initialize(IConfiguration configuration)
    {
        var projectId = configuration["Firebase:ProjectId"];
        var path = configuration["Firebase:ServiceAccountPath"];
        var json = configuration["Firebase:ServiceAccountJson"];

        var hasProject = !string.IsNullOrWhiteSpace(projectId);
        var hasJson = !string.IsNullOrWhiteSpace(json);
        var hasPath = !string.IsNullOrWhiteSpace(path);

        // مسار مضبوط وملفه مش موجود: نتجاوز بدون إيقاف التطبيق
        // (FCM يبقى معطلاً)، والتسجيل والدخول مالهمش علاقة بـFirebase
        if (!hasJson && hasPath && !File.Exists(path))
            return;

        if (!hasJson && !hasPath) return; // غير مضبوط: لا شيء للتهيئة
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
