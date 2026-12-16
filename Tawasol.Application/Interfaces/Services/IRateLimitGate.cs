namespace Tawasol.Application.Interfaces.Services;

// بوابة حدود المحاولات: نسخة ذاكرة سريعة من إعداد «قواعد حد
// المحاولات» المؤقت وقائمة استثناءات التجربة، لأن فحص حد الساعة
// بيحصل في تقسيم الـrate limiter المتزامن ومينفعش يستنى قاعدة
// البيانات في كل طلب.
//
// النسخة بتتحدّث عند بدء التشغيل، وبعد أي تغيير من الحكيم
// (إضافة/شيل استثناء أو قلب المفتاح)، وبتتجدد لوحدها كل دقيقة
// عشان أي نسخة تانية من السيرفر تلقط التغيير. لو قاعدة البيانات
// مش متاحة، آخر نسخة معروفة بتفضل شغالة، والافتراضي قبل أول
// قراءة ناجحة هو الحدود شغالة ومفيش استثناءات (الأأمن).
public interface IRateLimitGate
{
    // مفتاح القواعد المؤقت: true = حدود المحاولات شغالة على الكل
    // (ما عدا المستثنين)، false = موقوفة مؤقتاً عن الكل.
    bool IsEnabled { get; }

    // هاش بصمة الجهاز (GuestFingerprint.ComputeDevice) في قائمة
    // الاستثناءات؟
    bool IsExemptDeviceHash(string? deviceFingerprintHash);

    // الحساب المسجل في قائمة الاستثناءات؟
    bool IsExemptUser(Guid? userId);

    // يتجاوز حدود محاولات التبرع؟ (المفتاح مقفول، أو الجهاز
    // معتمد، أو الحساب معتمد)
    bool ShouldBypassDonationLimits(string? deviceFingerprintHash, Guid? userId);

    // إعادة قراءة الإعداد والقائمة من قاعدة البيانات دلوقتي.
    Task RefreshAsync(CancellationToken ct = default);
}
