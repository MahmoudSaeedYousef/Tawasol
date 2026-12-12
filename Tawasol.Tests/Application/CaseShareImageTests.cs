using System.Text;
using Tawasol.Application.Common.Sharing;
using Tawasol.Domain.Enums;
using Xunit;

namespace Tawasol.Tests.Application;

// صورة معاينة اللينك: فيسبوك وواتساب بيقروا الوسوم والصورة من غير توكن.
// الاختبارات دي بتمسك الحاجات اللي لو باظت المعاينة بترجع مربع رمادي:
// og:image مطلق، أبعاد صح، وصف قصير، والصورة الافتراضية نفسها سليمة وصغيرة.
public class CaseShareImageTests
{
    private static readonly Guid CaseId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly string PageUrl = "https://wasel.orderly365.top/c/" + CaseId;

    private static readonly CaseShareImageInfo CaseImage =
        new(PageUrl + "/image?v=abc", "image/jpeg", 1200, 900);

    private static CaseShareInfo Info(
        decimal target = 60_000m,
        decimal collected = 40_430m,
        CaseStatus status = CaseStatus.Published) =>
        new(CaseId, "عملية قلب مفتوح", "مريض محتاج عملية عاجلة", target, collected, status);

    [Fact]
    public void The_page_has_an_absolute_https_image_with_its_real_size()
    {
        var html = CaseSharePage.Render(Info(), PageUrl, CaseImage);

        Assert.Contains(
            "property=\"og:image\" content=\"https://wasel.orderly365.top/c/" + CaseId + "/image?v=abc\"",
            html);
        Assert.Contains("property=\"og:image:secure_url\" content=\"https://wasel.orderly365.top/c/" + CaseId + "/image?v=abc\"", html);
        Assert.Contains("property=\"og:image:type\" content=\"image/jpeg\"", html);
        Assert.Contains("property=\"og:image:width\" content=\"1200\"", html);
        Assert.Contains("property=\"og:image:height\" content=\"900\"", html);
        Assert.Contains("property=\"og:image:alt\"", html);
        Assert.Contains("name=\"twitter:card\" content=\"summary_large_image\"", html);
        Assert.Contains("name=\"twitter:image\"", html);
    }

    [Fact]
    public void The_title_in_the_preview_is_the_case_title_not_the_domain()
    {
        var html = CaseSharePage.Render(Info(), PageUrl, CaseImage);

        Assert.Contains("<title>عملية قلب مفتوح | واصل</title>", html);
        Assert.Contains("property=\"og:title\" content=\"عملية قلب مفتوح\"", html);
        Assert.Contains("property=\"og:site_name\" content=\"واصل\"", html);
    }

    [Fact]
    public void Without_an_image_the_page_points_at_the_brand_image()
    {
        // النسخة اللي من غير صورة جاهزة بتستخدم الصورة الافتراضية
        var html = CaseSharePage.Render(Info(), PageUrl);

        Assert.Contains("property=\"og:image\" content=\"" + PageUrl + "/image?v=brand\"", html);
        Assert.Contains("property=\"og:image:width\" content=\"1200\"", html);
        Assert.Contains("property=\"og:image:height\" content=\"630\"", html);
    }

    [Fact]
    public void The_preview_description_is_short_and_has_the_progress_and_the_remaining()
    {
        var description = CaseSharePage.ShareDescription(Info());

        Assert.True(description.Length <= CaseSharePage.PreviewDescriptionMaxLength,
            $"الوصف طوله {description.Length} حرف: {description}");
        Assert.Contains("67%", description);
        Assert.Contains("فاضل", description);
        Assert.Contains("19,570", description);
        Assert.Contains(description, CaseSharePage.Render(Info(), PageUrl, CaseImage));
    }

    [Fact]
    public void The_preview_description_never_goes_over_the_limit_even_with_big_amounts()
    {
        var description = CaseSharePage.ShareDescription(
            Info(target: 12_345_678m, collected: 11_111_111m));

        Assert.True(description.Length <= CaseSharePage.PreviewDescriptionMaxLength,
            $"الوصف طوله {description.Length} حرف: {description}");
    }

    [Fact]
    public void A_fulfilled_case_says_it_is_complete_instead_of_a_remaining_amount()
    {
        var description = CaseSharePage.ShareDescription(
            Info(collected: 60_000m, status: CaseStatus.Fulfilled));

        Assert.Contains("اكتملت", description);
        Assert.DoesNotContain("فاضل", description);
    }

    [Fact]
    public void The_brand_image_is_a_real_small_png()
    {
        var png = CaseShareImage.BrandPng();

        // توقيع PNG
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);
        // IHDR: العرض والطول
        Assert.Equal(CaseShareImage.Width, (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19]);
        Assert.Equal(CaseShareImage.Height, (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23]);
        // حجم معقول لفيسبوك (بيكاش الصورة، فمش عايزينها تقيلة)
        Assert.True(png.Length < 100_000, $"حجم الصورة الافتراضية {png.Length} بايت");
    }

    [Fact]
    public void The_brand_image_dimensions_are_read_back_from_the_file_itself()
    {
        var dimensions = CaseShareImage.TryReadDimensions(CaseShareImage.BrandPng());

        Assert.NotNull(dimensions);
        Assert.Equal(CaseShareImage.Width, dimensions!.Value.Width);
        Assert.Equal(CaseShareImage.Height, dimensions.Value.Height);
    }

    [Fact]
    public void Jpeg_dimensions_are_read_from_the_frame_header()
    {
        // JPEG مصغّر: SOI + APP0 + SOF0 بارتفاع ٤٠٠ وعرض ٦٤٠
        var jpeg = new byte[]
        {
            0xFF, 0xD8,
            0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0x00, 0x01, 0x01, 0x00,
            0x00, 0x01, 0x00, 0x01, 0x00, 0x00,
            0xFF, 0xC0, 0x00, 0x11, 0x08, 0x01, 0x90, 0x02, 0x80, 0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x01,
            0x03, 0x11, 0x01
        };

        var dimensions = CaseShareImage.TryReadDimensions(jpeg);

        Assert.NotNull(dimensions);
        Assert.Equal(640, dimensions!.Value.Width);
        Assert.Equal(400, dimensions.Value.Height);
    }

    [Fact]
    public void An_unknown_file_has_no_dimensions()
    {
        Assert.Null(CaseShareImage.TryReadDimensions(Encoding.UTF8.GetBytes("مش صورة")));
    }
}
