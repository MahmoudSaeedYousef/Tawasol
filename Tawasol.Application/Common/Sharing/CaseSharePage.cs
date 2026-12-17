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
// IsCaseImage بتفرّق صورة الحالة الحقيقية عن الصورة الافتراضية: جسم الصفحة
// بيعرض صورة الحالة لو موجودة، وبديل «شمس القرية» لو مفيش،
// بينما og:image بتفضل زي ما هي في الحالتين.
public record CaseShareImageInfo(
    string Url, string ContentType, int Width, int Height, bool IsCaseImage = false);

// صفحة HTML واحدة بتتولد من الكود، من غير أي ملف ستاتيك ولا مكتبة.
// هدفها إن لينك الحالة اللي بيتبعت على واتساب يبان محترم، ويفتح تطبيق واصل
// على الحالة نفسها، ولو التطبيق مش متسطب يقع على صفحة الحالة في الويب.
// الشكل فاتح بروح التطبيق (المعاينة المعتمدة): الحالة في المقدمة بصورتها
// والمتبقي هو الرقم البارز، وبعدها عناصر الثقة وزرار التحميل والخطوات.
public static class CaseSharePage
{
    // سكيم التطبيق: لازم يطابق الـintent filter في الموبايل
    public const string AppScheme = "wasel";

    // طول الوصف اللي بيظهر في الصفحة، والحد الأقصى لوصف المعاينة
    private const int VisibleDescriptionLength = 200;
    public const int PreviewDescriptionMaxLength = 120;

    public static string DeepLink(Guid caseId) => $"{AppScheme}://case/{caseId:D}";

    // صفحة الحالة على الويب: اللي ما عندوش التطبيق بيقع عليها بدل صفحة
    // التحميل، فيشوف الحالة ويتبرع من المتصفح على طول. بتتبني من أصل
    // رابط المشاركة نفسه فتفضل صح ورا الوكيل العكسي وعلى أي دومين.
    public static string WebCaseUrl(string pageUrl, Guid caseId) =>
        Uri.TryCreate(pageUrl, UriKind.Absolute, out var uri)
            ? $"{uri.Scheme}://{uri.Authority}/cases/{caseId:D}"
            : $"/cases/{caseId:D}";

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

    // نسخة من غير صورة جاهزة: المعاينة بالصورة الافتراضية، وجسم الصفحة بشمس القرية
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
        var remaining = Math.Max(0m, info.TargetAmount - info.CollectedAmount);
        var remainingText = remaining.ToString("N0", CultureInfo.InvariantCulture);
        var webCaseUrl = WebCaseUrl(pageUrl, info.Id);

        // معاينة واتساب/فيسبوك: سطر قصير بيحرّك الناس + التقدم والمتبقي، في حدود ١٢٠ حرف
        var preview = HtmlEncode(ShareDescription(info));
        var imageUrl = HtmlEncode(image.Url);

        // صورة الحالة في المقدمة لو موجودة، وبديل شمس القرية لو مفيش صورة.
        // صورة العرض بس هي اللي بتوصل هنا أصلاً (مفيش صور إثبات ولا وشوش مكشوفة
        // من المسار العام)، وog:image ما بتتغيرش في الحالتين.
        var heroBlock = image.IsCaseImage
            ? $"<img class=\"case-image\" src=\"{imageUrl}\" alt=\"{title}\">"
            : VillagePlaceholder;

        // المتبقي هو الرقم البارز لأنه اللي بيحرّك المتبرع؛ لو الحالة اكتملت
        // بيبان الاكتمال بدل «فاضل 0»
        var remainingBlock = remaining > 0
            ? $"فاضل {remainingText} ج.م"
            : "اكتملت والحمد لله";

        // زرار التحميل بيظهر بس لو رابط التحميل مضبوط في الإعدادات،
        // فمفيش زرار بلينك مكسور قبل أول رفع للـAPK. الخطوات معاه بس،
        // لأنها بتشرح التحميل والتثبيت والرجوع لنفس اللينك.
        // زرار الويب هو الأساسي: اللي ما عندوش التطبيق يكمل من المتصفح
        // على طول. زرار التحميل بعده وبيظهر بس لو رابط التحميل مضبوط،
        // فمفيش زرار بلينك مكسور قبل أول رفع للـAPK.
        var downloadBlock = string.IsNullOrWhiteSpace(downloadUrl)
            ? $"""
              <a class="download" href="{HtmlEncode(webCaseUrl)}">شوف الحالة وتبرّع من الويب</a>
              <p class="hint" id="hint">لو التطبيق متسطب هيفتح على الحالة، ولو مش متسطب هتكمل من الويب.</p>
              """
            : $"""
              <a class="download" href="{HtmlEncode(webCaseUrl)}">شوف الحالة وتبرّع من الويب</a>
              <a class="download download-secondary" href="{HtmlEncode(downloadUrl)}">
                <svg class="download-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 3v12"/><path d="m6 10 6 6 6-6"/><path d="M4 21h16"/></svg>
                نزّل التطبيق
              </a>
              <p class="hint" id="hint">لو التطبيق متسطب هيفتح على الحالة، ولو مش متسطب هتكمل من الويب أو تنزّل التطبيق.</p>
              """;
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
<link rel="preconnect" href="https://fonts.googleapis.com">
<link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
<link href="https://fonts.googleapis.com/css2?family=Baloo+Bhaijaan+2:wght@500;700;800&display=swap" rel="stylesheet">
<style>
:root { color-scheme: light; }
* { box-sizing: border-box; }
html, body { overflow-x: clip; }
body { margin: 0; min-height: 100vh; padding: 0 20px 40px; position: relative;
  background: linear-gradient(180deg, #dcecfb 0, #f4f9fe 190px, #ffffff 420px);
  color: #16324f;
  font-family: "Baloo Bhaijaan 2", "Segoe UI", Tahoma, "Noto Kufi Arabic", system-ui, sans-serif; }
body::before, body::after { content: ""; position: absolute; inset-inline: 0; width: 100%; height: 150px;
  border-radius: 50%; pointer-events: none; }
body::before { top: -105px; background: rgba(147, 197, 253, .38); }
body::after { bottom: -118px; background: linear-gradient(180deg, rgba(147, 197, 253, .35), rgba(246, 196, 83, .30)); }
main { position: relative; z-index: 1; width: 100%; max-width: 430px; margin: 0 auto; }
.brand { display: flex; align-items: center; justify-content: center; gap: 14px; padding: 26px 0 20px; }
.logo { width: 72px; height: 72px; flex: none; }
.brand-name { font-size: 30px; font-weight: 800; line-height: 1.25; color: #12365e; }
.brand-sub { font-size: 15px; font-weight: 700; color: #5b7a99; }
.hero { position: relative; border-radius: 22px; overflow: hidden; border: 1px solid #d7e7f7;
  background: #e8f3fd; box-shadow: 0 10px 28px rgba(18, 54, 94, .08); }
img, svg { max-width: 100%; }
.case-image, .village { display: block; width: 100%; max-width: 100%; height: auto; aspect-ratio: 16 / 9; object-fit: cover; }
.status { position: absolute; top: 14px; inset-inline-start: 14px; display: inline-flex; align-items: center; gap: 7px;
  font-size: 13px; font-weight: 800; padding: 5px 14px; border-radius: 999px;
  background: rgba(255, 255, 255, .94); color: #177245; box-shadow: 0 4px 14px rgba(18, 54, 94, .12); }
.status::before { content: ""; width: 9px; height: 9px; border-radius: 50%; background: #22b573; }
h1 { font-size: 25px; font-weight: 800; line-height: 1.55; margin: 22px 0 6px; color: #12365e; }
.desc { font-size: 16px; font-weight: 500; line-height: 1.9; color: #52708f; margin: 0 0 18px;
  display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
.progress-card { background: #ffffff; border: 1px solid #e2edf8; border-radius: 20px; padding: 16px 18px 14px;
  box-shadow: 0 8px 24px rgba(18, 54, 94, .06); margin-bottom: 16px; }
.progress-top { display: flex; align-items: baseline; justify-content: space-between; gap: 12px; margin-bottom: 10px; }
.remaining { font-size: 21px; font-weight: 800; color: #c07f0a; }
.pct { font-size: 20px; font-weight: 800; color: #177245; }
.bar { height: 13px; background: #e6eef6; border-radius: 999px; overflow: hidden; margin-bottom: 10px; }
.bar span { display: block; height: 100%; border-radius: 999px;
  background: linear-gradient(90deg, #f0b429, #22b573); width: {{percent}}%; }
.amounts { display: flex; justify-content: space-between; gap: 12px; font-size: 14px; font-weight: 700; color: #52708f; }
.trust { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; margin-bottom: 18px; }
.trust-item { min-width: 0; background: #eef5fc; border-radius: 18px; padding: 14px 8px 12px; text-align: center;
  font-size: 14px; font-weight: 800; line-height: 1.7; color: #1d4e79; }
.check { display: flex; align-items: center; justify-content: center; width: 34px; height: 34px; margin: 0 auto 8px;
  border: 2.5px solid #1d6fd1; border-radius: 50%; color: #1d6fd1; font-size: 18px; font-weight: 800; line-height: 1; }
.download { display: flex; align-items: center; justify-content: center; gap: 14px; width: 100%; padding: 17px;
  border-radius: 18px; font-size: 21px; font-weight: 800; text-decoration: none; color: #ffffff;
  background: linear-gradient(180deg, #2b83e6, #1663c7); box-shadow: 0 12px 26px rgba(22, 99, 199, .30); }
.download + .download { margin-top: 12px; }
.download-secondary { background: #eef5fc; color: #1663c7; box-shadow: none; border: 2px solid #bcd8f5; }
.download-icon { width: 26px; height: 26px; flex: none; }
.hint { text-align: center; font-size: 15px; font-weight: 700; color: #52708f; margin: 14px 0 0; line-height: 1.9; }
  border: 2.5px solid #f0b429; border-radius: 50%; color: #c07f0a; font-size: 19px; font-weight: 800; background: #ffffff; }
footer { text-align: center; font-size: 14px; font-weight: 700; color: #7b97b1; }
</style>
</head>
<body>
<main>
<header class="brand">
{{LogoImg}}
<div>
<div class="brand-name">واصل</div>
<div class="brand-sub">لجنة زكاة زاوية البقلي</div>
</div>
</header>
<section class="hero">
{{heroBlock}}
<span class="status">{{StatusLabel(info.Status)}}</span>
</section>
<h1>{{title}}</h1>
{{descriptionBlock}}
<section class="progress-card">
<div class="progress-top">
<span class="remaining">{{remainingBlock}}</span>
<span class="pct">{{percent}}%</span>
</div>
<div class="bar"><span></span></div>
<div class="amounts"><span>اتجمع {{collected}} ج.م</span><span>الهدف {{target}} ج.م</span></div>
</section>
<section class="trust">
<div class="trust-item"><span class="check">✓</span>مفيش نسبة بتتاخد من تبرعك</div>
<div class="trust-item"><span class="check">✓</span>كل حالة بتتراجع وتتوثّق قبل النشر</div>
<div class="trust-item"><span class="check">✓</span>التسليم بيتوثّق بإثبات</div>
</section>
{{downloadBlock}}
<footer>واصل · زاوية البقلي</footer>
</main>
<script>
(function () {
  // اللي عنده التطبيق يتحول على طول على تفاصيل الحالة من غير ما يشوف الصفحة.
  // اللي ما عندوش بيقع على صفحة الحالة في الويب بدل صفحة التحميل،
  // فيشوف الحالة ويتبرع من المتصفح، وزر تحميل التطبيق ظاهر هناك.
  // معاينة واتساب/فيسبوك ما بتتأثرش: الزواحف ما بتشغّلش جافاسكريبت
  // وبتقرا وسوم og من الصفحة دي زي ما هي.
  var webCaseUrl = "{{webCaseUrl}}";
  if (/Android/i.test(navigator.userAgent)) {
    // intent URL بيفتح التطبيق مباشرة وبيعدّي متصفحات فيسبوك وواتساب
    // الداخلية، وbrowser_fallback_url بيودي لصفحة الويب لو التطبيق
    // مش متسطب. المتصفحات الداخلية اللي بتتجاهل الـfallback بيغطيها
    // المؤقّت: لو الصفحة لسه ظاهرة بعد مهلة قصيرة يبقى التطبيق ما فتحش.
    var timer = setTimeout(function () {
      if (document.visibilityState === "visible") window.location.replace(webCaseUrl);
    }, 1800);
    document.addEventListener("visibilitychange", function () {
      if (document.visibilityState === "hidden") clearTimeout(timer);
    });
    window.location.href = "intent://case/{{info.Id:D}}#Intent;scheme=wasel;package=com.tawasol.app;S.browser_fallback_url=" + encodeURIComponent(webCaseUrl) + ";end";
  } else {
    // آيفون وديسكتوب: مفيش تطبيق يفتح، فعلى صفحة الويب على طول
    // بدل محاولة سكيم بتطلع رسالة خطأ في سفاري.
    window.location.replace(webCaseUrl);
  }
})();
</script>
</body>
</html>
""";
    }

    // لوجو واصل الحقيقي نفسه (wasel_logo_launch.png من الموبايل): دايرة ذهبية
    // كاملة متناسقة بأربع نقط، وواصل بين النقطتين اللي تحت. مضمّن في الصفحة
    // كصورة صغيرة عشان ما نحتاجش ملف ستاتيك ولا مسار إضافي.
    private const string LogoImg =
        "<img class=\"logo\" alt=\"واصل\" src=\"data:image/png;base64,"
        + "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"
        + "\">";

    // بديل صورة الحالة: شمس القرية — سما فاتحة وغيوم، شمس ذهبية جواها W،
    // بيوت زرقا بشبابيك منوّرة ونخلتين وأرض فاتحة. من غير أي وشوش.
    private const string VillagePlaceholder = """
        <svg class="village" viewBox="0 0 400 225" role="img" aria-label="شمس القرية" preserveAspectRatio="xMidYMid slice">
          <defs>
            <linearGradient id="wasel-sky" x1="0" y1="0" x2="0" y2="1">
              <stop offset="0" stop-color="#d9ecfc"/>
              <stop offset="1" stop-color="#f2f9fe"/>
            </linearGradient>
          </defs>
          <rect width="400" height="225" fill="url(#wasel-sky)"/>
          <ellipse cx="86" cy="52" rx="52" ry="17" fill="#ffffff" opacity=".9"/>
          <ellipse cx="322" cy="38" rx="42" ry="14" fill="#ffffff" opacity=".8"/>
          <g stroke="#f0b429" stroke-width="5" stroke-linecap="round">
            <path d="M200 18v14M152 34l10 10M248 34l-10 10M138 82h14M248 82h14"/>
          </g>
          <circle cx="200" cy="84" r="46" fill="#f6c453"/>
          <path d="M176 68l12 30 12-24 12 24 12-30" fill="none" stroke="#52708f" stroke-width="6" stroke-linecap="round" stroke-linejoin="round" opacity=".75"/>
          <rect y="188" width="400" height="37" fill="#f7fbff"/>
          <g>
            <polygon points="38,138 82,104 126,138" fill="#1663c7"/>
            <rect x="48" y="138" width="68" height="52" fill="#2b83e6"/>
            <rect x="72" y="154" width="20" height="20" fill="#fde9b8"/>
            <polygon points="158,150 200,120 242,150" fill="#2b83e6"/>
            <rect x="167" y="150" width="66" height="40" fill="#5aa2ec"/>
            <rect x="190" y="162" width="18" height="18" fill="#fde9b8"/>
            <polygon points="276,138 320,104 364,138" fill="#1663c7"/>
            <rect x="286" y="138" width="68" height="52" fill="#2b83e6"/>
            <rect x="310" y="154" width="20" height="20" fill="#fde9b8"/>
          </g>
          <g stroke="#177245" stroke-width="5" stroke-linecap="round" fill="none">
            <path d="M140 190v-42M140 148l-22-16M140 148l22-16M140 148v-24"/>
            <path d="M262 190v-42M262 148l-22-16M262 148l22-16M262 148v-24"/>
          </g>
        </svg>
        """;

    // صفحة الحالة المش موجودة: نفس الروح الفاتحة، من غير أي بيانات
    public static string RenderNotFound() => $$"""
<!DOCTYPE html>
<html lang="ar" dir="rtl">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>الحالة مش موجودة | واصل</title>
<meta name="robots" content="noindex">
<link rel="preconnect" href="https://fonts.googleapis.com">
<link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
<link href="https://fonts.googleapis.com/css2?family=Baloo+Bhaijaan+2:wght@500;700;800&display=swap" rel="stylesheet">
<style>
:root { color-scheme: light; }
* { box-sizing: border-box; }
body { margin: 0; min-height: 100vh; display: flex; align-items: center; justify-content: center; padding: 24px;
  background: linear-gradient(180deg, #dcecfb 0, #f4f9fe 220px, #ffffff 100%); color: #16324f;
  font-family: "Baloo Bhaijaan 2", "Segoe UI", Tahoma, "Noto Kufi Arabic", system-ui, sans-serif; }
.card { width: 100%; max-width: 420px; text-align: center; }
.logo { width: 72px; height: 72px; }
.brand { font-size: 24px; font-weight: 800; color: #12365e; margin: 10px 0 2px; }
.brand-sub { font-size: 14px; font-weight: 700; color: #5b7a99; margin-bottom: 22px; }
h1 { font-size: 22px; font-weight: 800; margin: 0 0 8px; }
p { font-size: 15px; font-weight: 500; line-height: 1.9; color: #52708f; margin: 0; }
</style>
</head>
<body>
<main class="card">
{{LogoImg}}
<div class="brand">واصل</div>
<div class="brand-sub">لجنة زكاة زاوية البقلي</div>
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



