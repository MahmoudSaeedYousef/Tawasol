using Xunit;
using Tawasol.Application.Common.Sharing;

namespace Tawasol.Tests.Application;

// استضافة الـAPK على سيرفرنا: اختيار رابط التحميل ومسار الملف.
// لو الاختيار ده باظ، الزرار يا يودي لصفحة تحذير Drive يا يختفي خالص.
public class AppDownloadTests
{
    [Fact]
    public void The_button_points_to_our_server_when_the_apk_is_uploaded()
    {
        Assert.Equal("/download/wasel.apk",
            AppDownload.PreferredDownloadUrl(apkOnServer: true, "1AbC_dEf-123"));
    }

    [Fact]
    public void The_button_falls_back_to_drive_before_the_first_server_upload()
    {
        Assert.Equal(
            "https://drive.usercontent.google.com/download?id=1AbC_dEf-123&export=download&confirm=t",
            AppDownload.PreferredDownloadUrl(apkOnServer: false, "1AbC_dEf-123"));
    }

    [Fact]
    public void No_apk_anywhere_means_no_button_and_no_broken_page()
    {
        Assert.Null(AppDownload.PreferredDownloadUrl(apkOnServer: false, null));
        Assert.Null(AppDownload.PreferredDownloadUrl(apkOnServer: false, ""));
    }

    [Fact]
    public void An_unconfigured_path_falls_back_to_the_default_inside_the_container()
    {
        var resolved = AppDownload.ResolvePath(null, "/app");

        Assert.Equal(
            Path.GetFullPath("/app/App_Data/downloads/Wasel.apk"), resolved);
        Assert.Equal(resolved, AppDownload.ResolvePath("   ", "/app"));
    }

    [Fact]
    public void A_relative_configured_path_resolves_from_the_content_root()
    {
        Assert.Equal(
            Path.GetFullPath("/app/custom/Wasel.apk"),
            AppDownload.ResolvePath("custom/Wasel.apk", "/app"));
    }

    [Fact]
    public void An_absolute_configured_path_is_used_as_is()
    {
        Assert.Equal("/srv/wasel/Wasel.apk",
            AppDownload.ResolvePath("/srv/wasel/Wasel.apk", "/app"));
    }

    [Fact]
    public void Availability_needs_a_real_non_empty_file()
    {
        var dir = Directory.CreateTempSubdirectory("wasel-apk-tests");
        try
        {
            var path = Path.Combine(dir.FullName, "Wasel.apk");
            Assert.False(AppDownload.IsAvailable(path));

            File.WriteAllBytes(path, []);
            Assert.False(AppDownload.IsAvailable(path));

            File.WriteAllBytes(path, [0x50, 0x4B]); // PK: بداية أي APK
            Assert.True(AppDownload.IsAvailable(path));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
