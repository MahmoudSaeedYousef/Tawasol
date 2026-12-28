namespace Tawasol.Application.Common.Security;

// قاعدة المرحلة الأولى (قرار محمود ولجنة زكاة زاوية البقلي،
// 2026-12-27): اللجنة شغالة على حالات ورقية موجودة عندها أصلاً،
// فإضافة حالات جديدة مقفولة مؤقتاً على فريق اللجنة (الباحث
// والحكيم) بس، عشان ما يجيش سيل حالات مكررة قبل ما الناس تفهم
// واصل. الزائر والمستخدم العادي والحساب المنتظر الاعتماد
// بيترفضوا قبل أي حفظ أو رفع ملفات.
//
// دي قاعدة مؤقتة لمرحلة الإطلاق الأولى، مش قاعدة دائمة: الفلو
// القديم (ضيف يملأ النموذج، يسجل دخول، يوثق هويته عند الإرسال،
// وبوابات الهوية والتسجيل وحدود الحالات والملفات) موجود زي ما
// هو تحت الغطا وما اتمسحش منه حاجة.
//
// الفتح لاحقاً لما اللجنة تقرر: StaffOnly تبقى false هنا، وترجع
// مداخل «إضافة حالة» في الموبايل والويب. مفيش تغيير تاني مطلوب
// في الباك إند.
public static class PhaseOneCaseCreationPolicy
{
    // مفتاح القاعدة كلها: true طول المرحلة الأولى.
    public const bool StaffOnly = true;

    public const string Code = "PHASE_ONE_STAFF_ONLY";

    public const string Message =
        "إضافة الحالات متاحة حالياً لفريق اللجنة فقط.";

    // null = يعدي وينشئ. غير كده كود ورسالة جاهزين للرد،
    // والـendpoint بيحوّل الكود لـ403.
    public static (string Code, string Message)? Block(IEnumerable<string> roles)
    {
        if (!StaffOnly)
            return null;

        var isStaff = roles.Any(role =>
            CaseAccess.IsHakim(role) || CaseAccess.IsResearcher(role));

        return isStaff ? null : (Code, Message);
    }
}
