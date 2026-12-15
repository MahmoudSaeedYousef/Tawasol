using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.ApproveCase;

public class ApproveCaseCommandHandler(
    ICaseRepository caseRepository,
    IUserRepository userRepository,
    INotificationRepository notificationRepository,
    ISmartNotificationService smartNotifications,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<ApproveCaseCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(ApproveCaseCommand request, CancellationToken ct)
    {
        // 1. جلب الحالة من الـ Repository (تأكد إن الـ Repository بـ Include لـ VerificationReports لو محتاجها)
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        // 2. تحديث الحالة في الـ Domain لـ Published وأنت باشا
        var previousStatus = @case.Status.ToString();
        @case.TransitionTo(CaseStatus.Published, actorId: request.ApprovedBy);
        
        // ⚡ 3. لقطة الذكاء: نجيب آخر تقرير بحث مضاف للحالة عشان نطلع منه ببيانات الباحث
        var latestReport = @case.VerificationReports
            .OrderByDescending(r => r.CreatedAt) // ترتيب تنازلي حسب وقت الإنشاء
            .FirstOrDefault();

        Notification? createdNotification = null;

        if (latestReport != null)
        {
            // لقطنا الـ ResearcherId النظيف من آخر تقرير
            var researcher = await userRepository.GetByIdAsync(latestReport.ResearcherId, ct);
            if (researcher != null)
            {
                var title = "تم نشر الحالة بنجاح! 🎉";
                var message = $"الحالة التي قمت ببحثها ميدانياً '{@case.Title}' أصبحت متاحة الآن للتبرعات.";
                
                // حفظ الإشعار في قاعدة البيانات
                var notification = new Notification(researcher.Id, title, message, @case.Id);
                await notificationRepository.AddAsync(notification, ct);
                createdNotification = notification;

                // للباحث ده حدث تشغيلي: محفوظ وبادج، وpush مجمع لو
                // الطابور كبر أو عدى وقت، بقرار المحرك.
                await smartNotifications.NotifyAsync(notification, researcher.DeviceToken,
                    new NotificationEventContext(
                        PushNotificationData.CasePublished,
                        NotificationRecipientRelation.Researcher,
                        NotificationPriority.Operational,
                        EventKey: $"{PushNotificationData.CasePublished}:{@case.Id}",
                        NotificationsEnabled: researcher.NotificationsEnabled), ct);
            }
        }

        // 4. حفظ كل التغييرات (تحديث الحالة + إضافة الإشعار) في وحدة عمل واحدة
        await unitOfWork.SaveChangesAsync(ct);

        await caseUpdateService.NotifyCaseStatusChangedAsync(
            @case.Id, previousStatus, @case.Status.ToString(), request.ApprovedBy, title: @case.Title);

        // النشر نفسه: بث لكل المستخدمين المسجّلين، عشان أي حد عنده التطبيق
        // يعرف إن فيه حالة جديدة نزلت (الحالة بتتحوّل لـ Published هنا)
        await caseUpdateService.NotifyCasePublishedAsync(@case.Id, @case.Title);

        // إشعار الباحث صاحب آخر تقرير، بعد الحفظ فقط
        if (createdNotification != null)
        {
            await caseUpdateService.NotifyNotificationCreatedAsync(
                createdNotification.UserId, createdNotification.Id, createdNotification.Title, createdNotification.Message);
        }
        
        return Result<bool>.Success(true, "Case approved and published successfully.");
    }
}