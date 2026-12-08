using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Infrastructure.Services;

public class FcmService : IFcmService
{
    private readonly ILogger<FcmService> _logger;

    public FcmService(IConfiguration configuration, ILogger<FcmService> logger)
    {
        _logger = logger;
        // التهيئة المشتركة (نفس تطبيق Firebase يستخدمه التحقق من رقم الهاتف)
        FirebaseSetup.Initialize(configuration);
    }

    public async Task SendNotificationAsync(string deviceToken, string title, string body, Dictionary<string, string>? data = null)
    {
        if (string.IsNullOrEmpty(deviceToken) || FirebaseApp.DefaultInstance == null) return;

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
            await FirebaseMessaging.DefaultInstance.SendAsync(message);
        }
        catch (FirebaseMessagingException ex)
        {
            _logger.LogWarning(ex,
                "FCM send failed for device token ending in {TokenTail}. MessagingErrorCode: {ErrorCode}",
                TokenTail(deviceToken), ex.MessagingErrorCode);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "FCM send failed unexpectedly for device token ending in {TokenTail}",
                TokenTail(deviceToken));
        }
    }

    // آخر ٦ حروف بس، عشان نعرف التوكن الغلط من غير ما نسجل التوكن كامل في اللوج.
    private static string TokenTail(string token) =>
        token.Length <= 6 ? token : token[^6..];
}
