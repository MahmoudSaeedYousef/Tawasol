namespace Tawasol.Application.Common.Sharing;

// استضافة APK واصل على سيرفرنا بدل Google Drive.
// Drive بيفرض صفحة تحذير («الملف كبير على فحص الفيروسات / ملف تنفيذي»)
// على أي ملف تنفيذي كبير مهما كان شكل الرابط، فالتحميل ما بيبدأش على طول.
// من سيرفرنا التحميل بيبدأ فورًا من غير أي صفحة وسيطة.
//
// الملف نفسه مش في الريبو: بيعيش على السيرفر بره صورة الحاوية
// (volume في compose.yaml: ./downloads على الهوست)، وبيترفع بأمر
// make upload-apk-server من مشروع الموبايل. أمر Drive زي ما هو احتياطي.
public static class AppDownload
{
    // المسار الثابت اللي زرار «نزّل التطبيق» بيشاور عليه
    public const string Route = "/download/wasel.apk";

    public const string FileName = "Wasel.apk";

    // نوع محتوى الـAPK الرسمي، عشان أندرويد يعرف إنه ملف تثبيت
    public const string ContentType = "application/vnd.android.package-archive";

    // مكان الملف الافتراضي جوه الحاوية لو الإعداد AppDownload:ApkPath فاضي.
    // نسبي لجذر المحتوى (/app)، والـvolume بيوصّله بـ/root/wasel/downloads على الهوست.
    public const string DefaultRelativePath = "App_Data/downloads/Wasel.apk";

    // بيحوّل الإعداد لمسار كامل: المطلق زي ما هو، والنسبي من جذر المحتوى،
    // والفاضي بيقع على الافتراضي.
    public static string ResolvePath(string? configuredPath, string contentRootPath)
    {
        var path = configuredPath?.Trim();
        if (string.IsNullOrEmpty(path))
            path = DefaultRelativePath;

        return Path.IsPathRooted(path)
            ? path
            : Path.GetFullPath(Path.Combine(contentRootPath, path));
    }

    // الملف موجود فعلًا وحجمه أكبر من صفر (رفع ناقص ما يتحسبش نسخة صالحة)
    public static bool IsAvailable(string resolvedPath)
    {
        var file = new FileInfo(resolvedPath);
        return file.Exists && file.Length > 0;
    }

    // الرابط اللي زرار التحميل في صفحة المشاركة بيشاور عليه:
    // سيرفرنا أولًا لو الـAPK مرفوع عليه، وإلا Drive كاحتياطي،
    // وإلا null والزرار ما بيظهرش والصفحة ما بتتكسرش.
    public static string? PreferredDownloadUrl(bool apkOnServer, string? googleDriveFileId) =>
        apkOnServer ? Route : CaseSharePage.DriveDownloadUrl(googleDriveFileId);
}
