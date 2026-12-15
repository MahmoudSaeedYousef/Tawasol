using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Infrastructure.Persistence;

namespace Tawasol.Infrastructure.Services;

public class FcmService : IFcmService
{
    private readonly ILogger<FcmService> _logger;
    private readonly AppDbContext _db;

    public FcmService(IConfiguration configuration, ILogger<FcmService> logger, AppDbContext db)
    {
        _logger = logger;
        _db = db;
        // التهيئة المشتركة (نفس تطبيق Firebase يستخدمه التحقق من رقم الهاتف)
        FirebaseSetup.Initialize(configuration);
    }

    // بيرجع نتيجة المحاولة بدل الصمت: عامل الـoutbox بيقرر
    // الإعادة بحدود وتنظيف التوكن الميت وبيسجل كل محاولة.
    // ما بيرميش أبدًا، ففشل المزوّد ما يوقعش أي عملية.
    public async Task<FcmSendResult> SendNotificationAsync(string deviceToken, string title, string body, Dictionary<string, string>? data = null)
    {
        if (string.IsNullOrEmpty(deviceToken))
            return FcmSendResult.Skipped("no_device_token", "مفيش توكن جهاز.");

        // سويتش الإشعارات وعد للمستخدم، فبيتفحص هنا في مكان واحد قبل أي
        // إرسال: كل مواقع الإنشاء (تأكيد تبرع، تعهد، تسليم، تذكيرات...) بتمر
        // من هنا، فمفيش موقع يقدر ينسى الفحص. الإشعار المحفوظ في قاعدة
        // البيانات بيفضل زي ما هو وبيبان في شاشة الإشعارات لو فتحها بنفسه؛
        // اللي بيقف هو التنبيه اللي بيصحّيه على الموبايل.
        if (!await PushAllowedAsync(deviceToken))
            return FcmSendResult.Skipped(
                "preference_off_or_no_owner",
                "الإشعارات مقفولة على حساب التوكن أو التوكن مالوش صاحب.");

        if (FirebaseApp.DefaultInstance == null)
            return FcmSendResult.Failure(
                "firebase_not_configured", "Firebase مش مهيأ على السيرفر.",
                isRetryable: true);

        var message = new Message()
        {
            Token = deviceToken,
            Notification = new FirebaseAdmin.Messaging.Notification()
            {
                Title = title,
                Body = body
            },
            Data = data
        };

        // ⚠️ الـ push طرفي: لو التوكن قديم أو Firebase وقع، العملية الأصلية (تأكيد تبرع،
        // تسليم، انتهاء تعهد) لازم تكمّل عادي. من غير الـ try/catch ده، أي فشل في الإرسال
        // بيرجع ترانزاكشن الداتابيز كلها (شوف VerifyDonation وConfirmDelivery وPledgeExpirationJob).
        try
        {
            var providerMessageId =
                await FirebaseMessaging.DefaultInstance.SendAsync(message);
            return FcmSendResult.Success(providerMessageId);
        }
        catch (FirebaseMessagingException ex)
        {
            _logger.LogWarning(ex,
                "FCM send failed for device token ending in {TokenTail}. MessagingErrorCode: {ErrorCode}",
                TokenTail(deviceToken), ex.MessagingErrorCode);
            return MapFailure(ex);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "FCM send failed unexpectedly for device token ending in {TokenTail}",
                TokenTail(deviceToken));
            return FcmSendResult.Failure(
                "send_exception", ex.Message, isRetryable: true);
        }
    }

    // تصنيف خطأ FCM لقرار العامل: Unregistered توكن ميت يتنضف
    // وما يتعادش، وأعطال المزوّد المؤقتة تتعاد بحدود، وأخطاء
    // الإعداد أو الطلب ما بتتصلحش بالإعادة على نفس الشكل.
    private static FcmSendResult MapFailure(FirebaseMessagingException ex) =>
        ex.MessagingErrorCode switch
        {
            MessagingErrorCode.Unregistered => FcmSendResult.Failure(
                "unregistered", ex.Message, isTokenInvalid: true),
            MessagingErrorCode.Unavailable or MessagingErrorCode.Internal
                or MessagingErrorCode.QuotaExceeded => FcmSendResult.Failure(
                ex.MessagingErrorCode.ToString(), ex.Message, isRetryable: true),
            _ => FcmSendResult.Failure(
                ex.MessagingErrorCode.ToString(), ex.Message)
        };

    // التوكن الواحد ممكن يكون مسجل على أكتر من حساب (جهاز اتبدل عليه
    // الحساب قبل ما التوكن يتمسح). لو أي حساب منهم قافل الإشعارات ما
    // بنبعتش: الجهاز ده هو اللي هيعرض التنبيه، وصاحب الإطفاء وعدناه إنه
    // مش هيوصله. وتوكن مالوش صاحب أصلًا ما بيتبعتلوش.
    // فشل قراءة التفضيل بيقفل الإرسال مش بيفتحه: الإشعار المحفوظ موجود،
    // وكسر وعد الإطفاء أسوأ من تنبيه فات.
    private async Task<bool> PushAllowedAsync(string deviceToken)
    {
        try
        {
            var owners = await _db.Users
                .AsNoTracking()
                .Where(u => u.DeviceToken == deviceToken)
                .Select(u => u.NotificationsEnabled)
                .ToListAsync();

            var allowed = owners.Count > 0 && owners.All(enabled => enabled);
            if (!allowed)
            {
                _logger.LogInformation(
                    "FCM push skipped for device token ending in {TokenTail}: notifications are off for its account.",
                    TokenTail(deviceToken));
            }
            return allowed;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "FCM push skipped for device token ending in {TokenTail}: could not read the notification preference.",
                TokenTail(deviceToken));
            return false;
        }
    }

    // آخر ٦ حروف بس، عشان نعرف التوكن الغلط من غير ما نسجل التوكن كامل في اللوج.
    private static string TokenTail(string token) =>
        token.Length <= 6 ? token : token[^6..];
}
