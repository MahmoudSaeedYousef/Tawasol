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
// على الحالة نفسها، ولو التطبيق مش متسطب يقول للمستخدم ينزّله.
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
        var deepLink = DeepLink(info.Id);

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
        var downloadBlock = string.IsNullOrWhiteSpace(downloadUrl)
            ? "<p class=\"hint\" id=\"hint\">لو التطبيق مش متسطب، نزّله الأول وبعدين افتح اللينك تاني.</p>"
            : $"""
              <a class="download" href="{HtmlEncode(downloadUrl)}">
                <svg class="download-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 3v12"/><path d="m6 10 6 6 6-6"/><path d="M4 21h16"/></svg>
                نزّل التطبيق
              </a>
              <p class="hint" id="hint">عشان تتبرع للحالة دي من التطبيق</p>
              <ol class="steps">
                <li><span class="step-number">١</span>نزّل التطبيق</li>
                <li><span class="step-number">٢</span>ثبّته على موبايلك</li>
                <li><span class="step-number">٣</span>دوس على اللينك تاني</li>
              </ol>
              <p class="steps-note">هتوصل للحالة على طول</p>
              """;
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
.download-icon { width: 26px; height: 26px; flex: none; }
.hint { text-align: center; font-size: 15px; font-weight: 700; color: #52708f; margin: 14px 0 0; line-height: 1.9; }
.steps { list-style: none; display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; padding: 0; margin: 22px 0 8px; }
.steps li { min-width: 0; text-align: center; font-size: 15px; font-weight: 800; color: #1d4e79; line-height: 1.7; }
.step-number { display: flex; align-items: center; justify-content: center; width: 42px; height: 42px; margin: 0 auto 8px;
  border: 2.5px solid #f0b429; border-radius: 50%; color: #c07f0a; font-size: 19px; font-weight: 800; background: #ffffff; }
.steps-note { text-align: center; font-size: 15px; font-weight: 700; color: #52708f; margin: 0 0 26px; }
footer { text-align: center; font-size: 14px; font-weight: 700; color: #7b97b1; }
</style>
</head>
<body>
<main>
<header class="brand">
{{LogoSvg}}
<div>
<div class="brand-name">واصل الخيري</div>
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
<footer>واصل الخيري · زاوية البقلي</footer>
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

    // شعار واصل: دايرة ذهبية كاملة بأربع نقط، واصل في النص بين النقطتين اللي تحت
    private const string LogoSvg = """
        <svg class="logo" viewBox="0 0 72 72" role="img" aria-label="واصل">
          <circle cx="36" cy="36" r="32" fill="#ffffff" stroke="#e8a812" stroke-width="5"/>
          <circle cx="24" cy="19" r="4.6" fill="#1d6fd1"/>
          <circle cx="48" cy="19" r="4.6" fill="#1d6fd1"/>
          <circle cx="25" cy="53" r="3.6" fill="#e8a812"/>
          <circle cx="47" cy="53" r="3.6" fill="#e8a812"/>
          <text x="36" y="43" text-anchor="middle" font-size="17" font-weight="800" fill="#12365e">واصل</text>
        </svg>
        """;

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
<title>الحالة مش موجودة | واصل الخيري</title>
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
{{LogoSvg}}
<div class="brand">واصل الخيري</div>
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

