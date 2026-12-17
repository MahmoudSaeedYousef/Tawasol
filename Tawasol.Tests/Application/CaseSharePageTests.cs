using Xunit;
using Tawasol.Application.Common.Sharing;
using Tawasol.Domain.Enums;

namespace Tawasol.Tests.Application;

// صفحة مشاركة الحالة: لينك عام على /c/{id} بيفتح التطبيق على الحالة.
// الاختبارات دي بتمسك الحاجات اللي لو باظت اللينك بيبقى بلا قيمة أو خطر:
// سكيم التطبيق، اتجاه الصفحة، وسوم المعاينة، وحقن HTML من عنوان الحالة.
public class CaseSharePageTests
{
    private static readonly Guid CaseId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private static CaseShareInfo Info(
        string title = "عملية قلب مفتوح",
        string? description = "مريض محتاج عملية عاجلة",
        decimal target = 60_000m,
        decimal collected = 40_430m,
        CaseStatus status = CaseStatus.Published) =>
        new(CaseId, title, description, target, collected, status);

    [Fact]
    public void The_page_tries_to_open_the_app_on_the_case()
    {
        var html = CaseSharePage.Render(Info(), "https://wasel.orderly365.top/c/" + CaseId);

        // التحويل تلقائي وفوري: intent URL لأندرويد بيفتح التطبيق لو
        // متسطب، والـfallback بيودي لصفحة الحالة في الويب لو مش متسطب.
        // آيفون وديسكتوب بيروحوا لصفحة الويب على طول.
        Assert.Contains(
            "intent://case/11111111-2222-3333-4444-555555555555#Intent;scheme=wasel;package=com.tawasol.app;S.browser_fallback_url=",
            html);
        Assert.Contains(
            "https://wasel.orderly365.top/cases/11111111-2222-3333-4444-555555555555",
            html);
        Assert.Contains("شوف الحالة وتبرّع من الويب", html);
        Assert.DoesNotContain("افتح التطبيق", html);
    }

    [Fact]
    public void The_web_case_url_comes_from_the_share_link_origin()
    {
        Assert.Equal(
            "https://wasel.orderly365.top/cases/" + CaseId,
            CaseSharePage.WebCaseUrl("https://wasel.orderly365.top/c/" + CaseId, CaseId));
        Assert.Equal(
            "/cases/" + CaseId,
            CaseSharePage.WebCaseUrl("not-a-url", CaseId));
    }

    [Fact]
    public void The_page_is_arabic_and_right_to_left()
    {
        var html = CaseSharePage.Render(Info(), "https://wasel.orderly365.top/c/" + CaseId);

        Assert.Contains("lang=\"ar\"", html);
        Assert.Contains("dir=\"rtl\"", html);
        Assert.Contains("<meta charset=\"utf-8\">", html);
    }

    [Fact]
    public void The_page_shows_the_title_and_the_progress()
    {
        var html = CaseSharePage.Render(Info(), "https://wasel.orderly365.top/c/" + CaseId);

        Assert.Contains("عملية قلب مفتوح", html);
        // 40,430 من 60,000 = 67%
        Assert.Contains(">67%<", html);
        Assert.Contains("width: 67%", html);
        Assert.Contains("40,430", html);
        Assert.Contains("60,000", html);
    }

    [Fact]
    public void The_page_has_open_graph_tags_for_the_whatsapp_preview()
    {
        var html = CaseSharePage.Render(Info(), "https://wasel.orderly365.top/c/" + CaseId);

        Assert.Contains("property=\"og:title\" content=\"عملية قلب مفتوح\"", html);
        Assert.Contains("property=\"og:description\"", html);
        // المعاينة فيها التقدم مش الوصف بس
        Assert.Contains("(67%)", html);
        Assert.Contains("property=\"og:url\" content=\"https://wasel.orderly365.top/c/" + CaseId + "\"", html);
    }

    [Fact]
    public void A_title_or_description_cannot_inject_html()
    {
        var html = CaseSharePage.Render(
            Info(title: "<script>alert(1)</script>", description: "<b>خطر</b>"),
            "https://wasel.orderly365.top/c/" + CaseId);

        Assert.DoesNotContain("<script>alert(1)</script>", html);
        Assert.DoesNotContain("<b>خطر</b>", html);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
        Assert.Contains("&lt;b&gt;خطر&lt;/b&gt;", html);
    }

    [Theory]
    [InlineData(0, 0, 0)]        // هدف صفر: مفيش قسمة على صفر
    [InlineData(0, 60_000, 0)]
    [InlineData(30_000, 60_000, 50)]
    [InlineData(40_430, 60_000, 67)]
    [InlineData(90_000, 60_000, 100)]  // تعدّى الهدف: بيتقفل على 100
    public void The_progress_percentage_is_clamped(int collected, int target, int expected)
    {
        Assert.Equal(expected, CaseSharePage.Percent(collected, target));
    }

    [Fact]
    public void A_fulfilled_case_still_shows_a_label()
    {
        Assert.Contains("اكتملت", CaseSharePage.Render(Info(status: CaseStatus.Fulfilled), "https://x/c/1"));
    }

    [Fact]
    public void The_not_found_page_says_the_case_is_missing_and_has_no_deep_link()
    {
        var html = CaseSharePage.RenderNotFound();

        Assert.Contains("الحالة مش موجودة", html);
        Assert.Contains("dir=\"rtl\"", html);
        Assert.DoesNotContain("wasel://", html);
    }

    [Fact]
    public void A_long_description_is_shortened()
    {
        var html = CaseSharePage.Render(Info(description: new string('ا', 500)), "https://x/c/1");

        Assert.Contains("…", html);
        Assert.DoesNotContain(new string('ا', 500), html);
    }

    [Fact]
    public void The_download_button_appears_only_with_a_configured_drive_file()
    {
        var downloadUrl = CaseSharePage.DriveDownloadUrl("1AbC_dEf-123");
        var withDownload = CaseSharePage.Render(
            Info(), "https://wasel.orderly365.top/c/" + CaseId, downloadUrl);
        var withoutDownload = CaseSharePage.Render(
            Info(), "https://wasel.orderly365.top/c/" + CaseId);

        Assert.Equal(
            "https://drive.usercontent.google.com/download?id=1AbC_dEf-123&export=download&confirm=t", downloadUrl);
        Assert.Contains("نزّل التطبيق", withDownload);
        // & بتتكتب &amp; في HTML والمتصفح بيقراها & عادي
        Assert.Contains(
            "href=\"https://drive.usercontent.google.com/download?id=1AbC_dEf-123&amp;export=download&amp;confirm=t\"",
            withDownload);
        // زرار الويب موجود في الحالتين، وزرار التحميل مع رابط التحميل بس
        Assert.Contains("شوف الحالة وتبرّع من الويب", withDownload);
        Assert.Contains("شوف الحالة وتبرّع من الويب", withoutDownload);
        Assert.DoesNotContain("دوس على اللينك تاني", withDownload);
        Assert.DoesNotContain("نزّل التطبيق", withoutDownload);
        Assert.DoesNotContain("drive.google.com", withoutDownload);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("https://drive.google.com/file/d/abc/view")]
    [InlineData("abc/def")]
    public void An_unconfigured_or_invalid_drive_file_id_gives_no_download_url(string? fileId)
    {
        Assert.Null(CaseSharePage.DriveDownloadUrl(fileId));
    }

    [Fact]
    public void The_page_uses_the_approved_light_design_with_trust_and_remaining()
    {
        var html = CaseSharePage.Render(
            Info(), "https://wasel.orderly365.top/c/" + CaseId,
            CaseSharePage.DriveDownloadUrl("1AbC_dEf-123"));

        Assert.Contains("color-scheme: light", html);
        Assert.Contains("Baloo Bhaijaan 2", html);
        Assert.Contains("class=\"brand-name\">واصل</div>", html);
        Assert.DoesNotContain("واصل الخيري", html);
        Assert.Contains("data:image/png;base64,", html);
        Assert.Contains("لجنة زكاة زاوية البقلي", html);
        // المتبقي هو الرقم البارز: 60,000 - 40,430 = 19,570
        Assert.Contains("فاضل 19,570 ج.م", html);
        Assert.Contains("الهدف 60,000 ج.م", html);
        Assert.Contains("مفيش نسبة بتتاخد من تبرعك", html);
        Assert.Contains("كل حالة بتتراجع وتتوثّق قبل النشر", html);
        Assert.Contains("التسليم بيتوثّق بإثبات", html);
    }

    [Fact]
    public void The_page_never_widens_past_the_phone_screen()
    {
        // موجات أعرض من الشاشة كانت بتوسّع الصفحة في متصفح فيسبوك على أندرويد
        // فالمحتوى يتزاح ويتقص من اليمين، بينما آيفون بيقص الزيادة
        var html = CaseSharePage.Render(Info(), "https://wasel.orderly365.top/c/" + CaseId);

        Assert.Contains("html, body { overflow-x: clip; }", html);
        Assert.Contains("inset-inline: 0; width: 100%", html);
        Assert.DoesNotContain("inset-inline: -12%", html);
        Assert.Contains("img, svg { max-width: 100%; }", html);
        Assert.Contains("grid-template-columns: repeat(3, minmax(0, 1fr))", html);
        Assert.Contains(".trust-item { min-width: 0;", html);
        Assert.DoesNotContain("class=\"steps\"", html);
    }

    [Fact]
    public void A_case_without_an_image_shows_the_village_placeholder()
    {
        var html = CaseSharePage.Render(Info(), "https://wasel.orderly365.top/c/" + CaseId);

        Assert.Contains("class=\"village\"", html);
        Assert.DoesNotContain("class=\"case-image\"", html);
        // og:image بتفضل الصورة الافتراضية زي ما هي لمعاينة واتساب
        Assert.Contains("/image?v=brand", html);
    }

    [Fact]
    public void A_case_with_an_image_shows_it_in_the_page_body()
    {
        var image = new CaseShareImageInfo(
            "https://wasel.orderly365.top/c/" + CaseId + "/image?v=abc",
            "image/jpeg", 800, 600, IsCaseImage: true);
        var html = CaseSharePage.Render(
            Info(), "https://wasel.orderly365.top/c/" + CaseId, image);

        Assert.Contains("class=\"case-image\"", html);
        Assert.Contains("/image?v=abc", html);
        Assert.DoesNotContain("class=\"village\"", html);
    }
}


