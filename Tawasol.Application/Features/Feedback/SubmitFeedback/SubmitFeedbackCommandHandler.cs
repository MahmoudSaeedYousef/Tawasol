using MediatR;
using Tawasol.Application.Common.Feedback;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Application.Features.Feedback.SubmitFeedback;

public class SubmitFeedbackCommandHandler(
    IFeedbackMessageRepository repository,
    ISettingsService settingsService,
    IUnitOfWork unitOfWork,
    IRateLimitGate rateLimitGate,
    ICaseUpdateService? caseUpdateService = null)
    : IRequestHandler<SubmitFeedbackCommand, Result<bool>>
{
    // أكواد أخطاء ثابتة الـendpoint بيحوّلها لكود HTTP واضح:
    // مقفول 403، حد إزعاج 429، وباقي المدخلات 400
    public const string Disabled = "FEEDBACK_DISABLED";
    public const string InvalidType = "FEEDBACK_INVALID_TYPE";
    public const string MessageRequired = "FEEDBACK_MESSAGE_REQUIRED";
    public const string MessageTooLong = "FEEDBACK_MESSAGE_TOO_LONG";
    public const string PhoneInvalid = "FEEDBACK_PHONE_INVALID";
    public const string TrackingCodeInvalid = "FEEDBACK_TRACKING_CODE_INVALID";
    public const string RateLimited = "FEEDBACK_RATE_LIMITED";

    public async Task<Result<bool>> Handle(SubmitFeedbackCommand request, CancellationToken ct)
    {
        // مفتاح الحكيم لقفل الاستقبال: مقفول يعني مفيش رسائل جديدة
        // خالص، والعملاء بيخفوا المدخل من الإعدادات العامة. الافتراضي
        // مفتوح لو الصف لسه ما اتكتبش.
        var enabled = await settingsService.GetBoolAsync(
            AppSettingKeys.FeedbackEnabled, fallback: true, ct);
        if (!enabled)
            return Result<bool>.Failure(Disabled,
                "استقبال الشكاوى والاقتراحات مقفول دلوقتي. جرّب تاني بعدين.");

        if (!FeedbackValues.TryParseType(request.Type, out var type))
            return Result<bool>.Failure(InvalidType, "اختار نوع الرسالة الأول.");

        var message = request.Message?.Trim() ?? string.Empty;
        if (message.Length == 0)
            return Result<bool>.Failure(MessageRequired, "اكتب رسالتك الأول.");
        if (message.Length > FeedbackMessage.MaxMessageLength)
            return Result<bool>.Failure(MessageTooLong,
                "الرسالة طويلة. اختصرها شوية وحاول تاني.");

        // الرقم اختياري والمجهول مسموح. لو اتبعت بيتنسّق بصيغة
        // النظام الموحدة (01xxxxxxxxx) ولازم يكون موبايل مصري
        // صحيح، عشان الإدارة تقدر تتواصل لو قررت، وحد الرقم
        // يتحسب على نفس الصيغة مهما اتكتبت.
        string? contactPhone = null;
        if (!string.IsNullOrWhiteSpace(request.ContactPhone))
        {
            var normalized = PhoneNumber.Normalize(request.ContactPhone);
            if (!PhoneNumber.IsEgyptianMobile(normalized))
                return Result<bool>.Failure(PhoneInvalid,
                    "اكتب رقم موبايل صحيح، أو سيبه فاضي وابعت من غير رقم.");
            contactPhone = normalized;
        }

        // كود متابعة التبرع اختياري ونص قصير زي ما اتكتب: ما
        // بنتحققش من وجود التبرع ولا بنرجع أي بيانات عنه، عشان
        // المسار العام ده ما يبقاش باب لمعرفة بيانات تبرع حد.
        string? trackingCode = null;
        if (!string.IsNullOrWhiteSpace(request.DonationTrackingCode))
        {
            trackingCode = request.DonationTrackingCode.Trim();
            if (trackingCode.Length > FeedbackMessage.MaxDonationTrackingCodeLength
                || trackingCode.Any(char.IsControl))
                return Result<bool>.Failure(TrackingCodeInvalid,
                    "كود متابعة التبرع طويل. اتأكد منه أو سيبه فاضي.");
        }

        // حدود ضد الإزعاج من الجدول نفسه (بتفضل بعد إعادة تشغيل
        // السيرفر، وحد الرقم نافذته 30 يوم): نفس العنوان 5/24
        // ساعة، ونفس الرقم 5/30 يوم. العنوان بيتخزن هاشه بس.
        // مفتاح قواعد حد المحاولات المؤقت مقفول عند الحكيم وقت
        // التجربة بيوقف الحدين دول زي باقي حدود المعدل، ومفتاح
        // قفل الاستقبال نفسه شغال في الحالتين.
        var ipHash = GuestFingerprint.Compute(request.IpAddress, null);
        var now = DateTime.UtcNow;
        if (rateLimitGate.IsEnabled)
        {
            if (ipHash is not null)
            {
                var window = TimeSpan.FromHours(24);
                var since = now.Subtract(window);
                var recent = await repository.CountByIpHashSinceAsync(ipHash, since, ct);
                if (recent >= FeedbackValues.MaxPerIpPerDay)
                {
                    var relevant = await repository.GetIpHashCreatedAtAsync(
                        ipHash, since, recent - FeedbackValues.MaxPerIpPerDay, ct);
                    return Result<bool>.Failure(RateLimited,
                        "وصلتنا رسائل كتير من نفس المكان النهاردة. جرّب تاني بكرة.",
                        FeedbackValues.RetryAfterSeconds(relevant, now, window));
                }
            }

            if (contactPhone is not null)
            {
                var window = TimeSpan.FromDays(30);
                var since = now.Subtract(window);
                var recent = await repository.CountByContactPhoneSinceAsync(
                    contactPhone, since, ct);
                if (recent >= FeedbackValues.MaxPerPhonePer30Days)
                {
                    var relevant = await repository.GetContactPhoneCreatedAtAsync(
                        contactPhone, since, recent - FeedbackValues.MaxPerPhonePer30Days, ct);
                    return Result<bool>.Failure(RateLimited,
                        "وصلتنا رسائل كتير من الرقم ده. جرّب تاني بعد فترة.",
                        FeedbackValues.RetryAfterSeconds(relevant, now, window));
                }
            }
        }

        var feedback = new FeedbackMessage(
            type, message, contactPhone, trackingCode, ipHash, now);
        await repository.AddAsync(feedback, ct);
        await unitOfWork.SaveChangesAsync(ct);

        // إشارة صامتة للحكيم بس (معرّف ونوع وحالة): قائمته
        // وعدّاده المفتوحين يتحدثوا، من غير نص ولا رقم تواصل
        if (caseUpdateService is not null)
            await caseUpdateService.NotifyFeedbackMessageCreatedAsync(
                feedback.Id, feedback.Type.ToString(), feedback.Status.ToString());

        // تأكيد استلام بس: مفيش id ولا كود متابعة ولا وعد برد
        return Result<bool>.Success(true, "وصلتنا رسالتك. شكراً ليك.");
    }
}
