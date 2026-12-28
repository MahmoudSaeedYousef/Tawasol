namespace Tawasol.Application.Common.CaseReports;

// حدود بلاغات «بلّغ عن حالة» (قرار محمود 2026-12-28) عشان
// اللجنة ما تتغرقش: نفس رقم التواصل 3 بلاغات في 30 يوم، ونفس
// عنوان الشبكة (بهاشه) 5 بلاغات في اليوم. الحدود بتتحسب من
// البلاغات المحفوظة نفسها في قاعدة البيانات، فهي ثابتة عبر
// إعادة التشغيل ومش مربوطة بمفتاح قواعد حد المحاولات المؤقت.
public static class CaseReportLimits
{
    public const int MaxPerContactPhone = 3;
    public const int ContactPhoneWindowDays = 30;
    public const int MaxPerIpHash = 5;
    public const int IpHashWindowHours = 24;
}
