using System.Globalization;
using System.Net;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Common.Sharing;

// بيانات الحالة اللي بتظهر في صفحة المشاركة العامة.
// مفيش أسماء ولا بيانات تواصل ولا ملاحظات داخلية: بس العنوان والوصف والتقدم.
public record CaseShareInfo(
    Guid Id,
    string Title,
    string? Description,
    decimal TargetAmount,
    decimal CollectedAmount,
    CaseStatus Status);

// صورة المعاينة: رابط مطلق https + أبعادها الحقيقية.
// الأبعاد لازم تطلع في الوسوم عشان فيسبوك وواتساب يعرضوا الكارت صح من أول مرة.
public record CaseShareImageInfo(string Url, string ContentType, int Width, int Height);

// صفحة HTML واحدة بتتولد من الكود، من غير أي ملف ستاتيك ولا مكتبة.
// هدفها إن لينك الحالة اللي بيتبعت على واتساب يبان محترم، ويفتح تطبيق واصل
// على الحالة نفسها، ولو التطبيق مش متسطب يقول للمستخدم ينزّله.
public static class CaseSharePage
{
    // سكيم التطبيق: لازم يطابق الـintent filter في الموبايل
    public const string AppScheme = "wasel";

    // طول الوصف اللي بيظهر في الصفحة، والحد الأقصى لوصف المعاينة
    private const int VisibleDescriptionLength = 200;
    public const int PreviewDescriptionMaxLength = 120;

    public static string DeepLink(Guid caseId) => $"{AppScheme}://case/{caseId:D}";

    // رابط تحميل التطبيق مباشرة من Google Drive من غير ما المستخدم يعدي على صفحة Drive.
    // المعرّف بييجي من الإعدادات AppDownload:GoogleDriveFileId (أو متغير البيئة
    // AppDownload__GoogleDriveFileId) بعد أول رفع للـAPK، ومش مكتوب هنا عشان
    // الملف الواحد اللي بيستبدل نفسه يفضل رابطه ثابت من غير تعديل كود.
    // لو الإعداد فاضي أو مش معرّف ملف سليم بيرجع null والزرار ما بيظهرش.
    public static string? DriveDownloadUrl(string? googleDriveFileId)
    {
        var id = googleDriveFileId?.Trim();
        if (string.IsNullOrEmpty(id) || id.Length > 200
            || id.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
            return null;

        // صيغة drive.usercontent مع confirm=t بتعدّي صفحة تحذير Drive للملفات الكبيرة
        // القابلة للتثبيت؛ صيغة drive.google.com/uc بتحوّل لصفحة التحذير وبتشيل confirm
        // (too large to scan for viruses) فالتحميل يبدأ على طول
        return $"https://drive.usercontent.google.com/download?id={Uri.EscapeDataString(id)}&export=download&confirm=t";
    }

    // نسخة من غير صورة جاهزة: بتستخدم الصورة الافتراضية بلون البراند
    public static string Render(CaseShareInfo info, string pageUrl, string? downloadUrl = null) =>
        Render(info, pageUrl, new CaseShareImageInfo(
            $"{pageUrl}/image?v=brand", "image/png", CaseShareImage.Width, CaseShareImage.Height), downloadUrl);

    public static string Render(CaseShareInfo info, string pageUrl, CaseShareImageInfo image,
        string? downloadUrl = null)
    {
        var title = HtmlEncode(info.Title);
        var description = Shorten(info.Description, VisibleDescriptionLength);
        var percent = Percent(info.CollectedAmount, info.TargetAmount);
        var collected = info.CollectedAmount.ToString("N0", CultureInfo.InvariantCulture);
        var target = info.TargetAmount.ToString("N0", CultureInfo.InvariantCulture);
        var deepLink = DeepLink(info.Id);

        // معاينة واتساب/فيسبوك: سطر قصير بيحرّك الناس + التقدم والمتبقي، في حدود ١٢٠ حرف
        var preview = HtmlEncode(ShareDescription(info));
        var imageUrl = HtmlEncode(image.Url);

        // زرار التحميل بيظهر بس لو رابط التحميل مضبوط في الإعدادات،
        // فمفيش زرار بلينك مكسور قبل أول رفع للـAPK
        var downloadBlock = string.IsNullOrWhiteSpace(downloadUrl)
            ? string.Empty
            : $"<a class=\"download\" href=\"{HtmlEncode(downloadUrl)}\">نزّل التطبيق</a>";
        var hintText = string.IsNullOrWhiteSpace(downloadUrl)
            ? "لو التطبيق مش متسطب، نزّله الأول وبعدين افتح اللينك تاني."
            : "ما عندكش التطبيق؟ نزّله وثبّته، وبعدين افتح اللينك ده تاني عشان توصل للحالة.";
        var hintAfterTimeout = string.IsNullOrWhiteSpace(downloadUrl)
            ? "لو التطبيق متسطب عندك هيفتح على الحالة على طول."
            : "ما عندكش التطبيق؟ نزّله من زرار «نزّل التطبيق» وثبّته وبعدين افتح اللينك ده تاني عشان توصل للحالة.";

        var descriptionBlock = description.Length > 0
            ? $"<p class=\"desc\">{HtmlEncode(description)}</p>"
            : string.Empty;

        return $$"""
<!DOCTYPE html>
<html lang="ar" dir="rtl">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{{title}} | واصل</title>
<meta property="og:type" content="website">
<meta property="og:site_name" content="واصل">
<meta property="og:title" content="{{title}}">
<meta property="og:description" content="{{preview}}">
<meta property="og:url" content="{{HtmlEncode(pageUrl)}}">
<meta property="og:image" content="{{imageUrl}}">
<meta property="og:image:secure_url" content="{{imageUrl}}">
<meta property="og:image:type" content="{{image.ContentType}}">
<meta property="og:image:width" content="{{image.Width}}">
<meta property="og:image:height" content="{{image.Height}}">
<meta property="og:image:alt" content="{{title}}">
<meta name="twitter:card" content="summary_large_image">
<meta name="twitter:title" content="{{title}}">
<meta name="twitter:description" content="{{preview}}">
<meta name="twitter:image" content="{{imageUrl}}">
<link rel="canonical" href="{{HtmlEncode(pageUrl)}}">
<style>
:root { color-scheme: dark; }
* { box-sizing: border-box; }
body { margin: 0; min-height: 100vh; display: flex; align-items: center; justify-content: center; padding: 24px;
  background: #0b1526; color: #e2e8f0;
  font-family: "Segoe UI", Tahoma, "Noto Kufi Arabic", system-ui, sans-serif; }
.card { width: 100%; max-width: 420px; background: #111c33; border: 1px solid #1f2f4d; border-radius: 18px;
  padding: 24px; text-align: center; }
.brand { font-size: 14px; font-weight: 700; color: #7dd3fc; margin-bottom: 12px; }
.status { display: inline-block; font-size: 12px; padding: 4px 12px; border-radius: 999px;
  background: #1e3a5f; color: #bae6fd; margin-bottom: 14px; }
h1 { font-size: 20px; line-height: 1.6; margin: 0 0 10px; }
.desc { font-size: 14px; line-height: 1.8; color: #94a3b8; margin: 0 0 18px; }
.pct { font-size: 34px; font-weight: 700; margin: 6px 0 10px; color: #34d399; }
.bar { height: 10px; background: #1e293b; border-radius: 999px; overflow: hidden; margin-bottom: 10px; }
.bar span { display: block; height: 100%; background: linear-gradient(90deg, #22d3ee, #34d399); width: {{percent}}%; }
.amounts { font-size: 14px; color: #cbd5e1; margin-bottom: 20px; }
.open { display: block; width: 100%; padding: 14px; border: 0; border-radius: 12px; font-size: 16px;
  font-weight: 700; background: #22d3ee; color: #062a33; text-decoration: none; }
.download { display: block; width: 100%; padding: 14px; border: 0; border-radius: 12px; font-size: 16px;
  font-weight: 700; background: #22d3ee; color: #062a33; text-decoration: none; }
.hint { font-size: 13px; color: #94a3b8; margin: 14px 0 0; line-height: 1.8; }
</style>
</head>
<body>
<main class="card">
<div class="brand">واصل</div>
<span class="status">{{StatusLabel(info.Status)}}</span>
<h1>{{title}}</h1>
{{descriptionBlock}}
<div class="pct">{{percent}}%</div>
<div class="bar"><span></span></div>
<div class="amounts">اتجمع {{collected}} من {{target}} ج.م</div>
{{downloadBlock}}
<p class="hint" id="hint">{{hintText}}</p>
</main>
<script>
(function () {
  // اللي عنده التطبيق يتحول على طول على تفاصيل الحالة من غير ما يشوف الصفحة.
  // أندرويد: intent URL بيفتح التطبيق مباشرة وبيعدّي متصفحات فيسبوك وواتساب
  // الداخلية اللي بتمنع السكيم العادي من غير دوسة. غير كده السكيم نفسه.
  // لو التطبيق مش متسطب التحويل بيفشل في صمت والصفحة تفضل بزرار التحميل.
  var deepLink = "{{deepLink}}";
  var hint = document.getElementById("hint");
  setTimeout(function () { hint.textContent = "{{hintAfterTimeout}}"; }, 2500);
  if (/Android/i.test(navigator.userAgent)) {
    window.location.href = "intent://case/{{info.Id:D}}#Intent;scheme=wasel;package=com.tawasol.app;end";
  } else {
    window.location.href = deepLink;
  }
})();
</script>
</body>
</html>
""";
    }

    // صفحة الحالة المش موجودة: نفس الشكل، من غير أي بيانات
    public static string RenderNotFound() => """
<!DOCTYPE html>
<html lang="ar" dir="rtl">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>الحالة مش موجودة | واصل</title>
<meta name="robots" content="noindex">
<style>
:root { color-scheme: dark; }
* { box-sizing: border-box; }
body { margin: 0; min-height: 100vh; display: flex; align-items: center; justify-content: center; padding: 24px;
  background: #0b1526; color: #e2e8f0;
  font-family: "Segoe UI", Tahoma, "Noto Kufi Arabic", system-ui, sans-serif; }
.card { width: 100%; max-width: 420px; background: #111c33; border: 1px solid #1f2f4d; border-radius: 18px;
  padding: 28px 24px; text-align: center; }
.brand { font-size: 14px; font-weight: 700; color: #7dd3fc; margin-bottom: 16px; }
h1 { font-size: 20px; margin: 0 0 10px; }
p { font-size: 14px; line-height: 1.8; color: #94a3b8; margin: 0; }
</style>
</head>
<body>
<main class="card">
<div class="brand">واصل</div>
<h1>الحالة مش موجودة</h1>
<p>يمكن اللينك قديم أو الحالة اتشالت.</p>
</main>
</body>
</html>
""";

    // وصف المعاينة: سطر بيحرّك الناس + نسبة التقدم والمتبقي، في حدود ١٢٠ حرف.
    // مش وصف الحالة الطويل: ده اللي بيظهر تحت العنوان في واتساب وفيسبوك.
    public static string ShareDescription(CaseShareInfo info)
    {
        var collected = info.CollectedAmount.ToString("N0", CultureInfo.InvariantCulture);
        var target = info.TargetAmount.ToString("N0", CultureInfo.InvariantCulture);
        var percent = Percent(info.CollectedAmount, info.TargetAmount);
        var remaining = Math.Max(0m, info.TargetAmount - info.CollectedAmount);
        var remainingText = remaining.ToString("N0", CultureInfo.InvariantCulture);

        var full = info.Status switch
        {
            CaseStatus.Fulfilled =>
                $"الحالة اكتملت والحمد لله: اتجمع {collected} من {target} ج.م. شكراً لكل اللي ساهم.",
            _ when remaining <= 0 =>
                $"الحالة وصلت هدفها: اتجمع {collected} من {target} ج.م ({percent}%).",
            _ => $"كل جنيه بيفرق: اتجمع {collected} من {target} ج.م ({percent}%)، فاضل {remainingText} ج.م."
        };

        if (full.Length <= PreviewDescriptionMaxLength)
            return full;

        // لو الأرقام طويلة: نسخة أقصر، وبعدها قص آمن
        var shortVersion = $"اتجمع {collected} من {target} ج.م ({percent}%)، فاضل {remainingText} ج.م.";

        return shortVersion.Length <= PreviewDescriptionMaxLength
            ? shortVersion
            : shortVersion[..(PreviewDescriptionMaxLength - 1)].TrimEnd() + "…";
    }

    // اسم الحالة اللي بيتعرض للمستخدم في الصفحة
    public static string StatusLabel(CaseStatus status) => status switch
    {
        CaseStatus.Published => "منشورة وبتستقبل تبرعات",
        CaseStatus.Fulfilled => "اكتملت",
        _ => "حالة"
    };

    // النسبة بالصحيح من 0 لـ 100، والقسمة على صفر بترجع 0
    public static int Percent(decimal collected, decimal target)
    {
        if (target <= 0) return 0;

        var percent = Math.Round(collected * 100m / target, MidpointRounding.AwayFromZero);

        return (int)Math.Clamp(percent, 0m, 100m);
    }

    private static string Shorten(string? text, int maxLength)
    {
        var trimmed = text?.Trim() ?? string.Empty;

        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength].TrimEnd() + "…";
    }

    private static string HtmlEncode(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
}
