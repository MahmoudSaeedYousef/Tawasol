using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Notifications.Decision;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Commands.RejectDonation;

public class RejectDonationCommandHandler(
    IDonationRepository donationRepository,
    ICaseRepository caseRepository,
    IUserRepository userRepository,
    INotificationRepository notificationRepository,
    ISmartNotificationService smartNotifications,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    // اختياري لاختبارات البناء اليدوي، وDI بيحقنه: الـpush بيعدي
    // على محرك القرار وتفضيلات المتبرع قبل ما يطلع.
    ISmartNotificationService? smartNotifications = null,
    IReviewQueueNotifier? reviewQueueNotifier = null)
    : IRequestHandler<RejectDonationCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(RejectDonationCommand request, CancellationToken ct)
    {
        await unitOfWork.BeginTransactionAsync(ct);

        try
        {
            // قفل صف التبرع: تأكيد ورفض في نفس اللحظة ما يعدّوش الاتنين
            var donation = await donationRepository.GetByIdForUpdateAsync(request.DonationId, ct);
            if (donation == null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("التبرع مش موجود.");
            }

            try
            {
                // الرفض مسموح للتبرع المعلّق بس، ومش بيلمس مبلغ الحالة المجمّع
                donation.Reject(request.Reason);
            }
            catch (DomainException ex)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure(ex.Message);
            }

            // المبلغ المتعهد بيه بيرجع للمتبقي، ولو الحالة كانت معلنة اكتمال
            // بترجع تتفتح لوحدها (الإقفال محسوب من المتعهد بيه). تبرع الضيف
            // محجوز في المتعهد بيه زي المسجل، فبيتحرر بنفس الطريقة. والمزامنة
            // من المعلّق الأول عشان حجز قديم مش في العمود مايبوّظش التحرير.
            if (donation.CaseId.HasValue)
            {
                var @case = await caseRepository.GetByIdForUpdateAsync(donation.CaseId.Value, ct);
                if (@case is not null)
                {
                    var pledged = await donationRepository.SumPendingByCaseAsync(@case.Id, ct);
                    @case.SetPledgedAmount(pledged);
                    @case.ReleasePledge(donation.Amount ?? 0);
                }
            }

            // إشعار المتبرع المحفوظ بيتحفظ مع الرفض نفسه في نفس الترانزاكشن:
            // سبب الرفض كامل هنا جوه التطبيق، والـpush اللي بيطلع على شاشة
            // القفل عام من غير سبب ولا مبلغ. تبرع الضيف مالوش حساب فمالوش
            // إشعار، وبيتابع بالكود المرجعي زي ما هو.
            Notification? donorNotification = null;
            User? donor = null;
            if (donation.DonorId.HasValue)
            {
                donor = await userRepository.GetByIdAsync(donation.DonorId.Value, ct);
                if (donor is not null)
                {
                    var reason = string.IsNullOrWhiteSpace(donation.RejectionReason)
                        ? "راجع تفاصيل التبرع داخل التطبيق."
                        : $"سبب الرفض: {donation.RejectionReason}";
                    donorNotification = new Notification(
                        donor.Id, "تم رفض تبرعك", reason, donation.CaseId);
                    await notificationRepository.AddAsync(donorNotification, ct);

                    // قرار المحرك بيتسجل على صف الـoutbox جوه نفس
                    // الترانزاكشن، ونص الـpush عام من غير سبب ولا
                    // مبلغ. الإرسال من العامل الخلفي بعد الـcommit
                    // بس، فمفيش push عن رفض ما اتحفظش.
                    await smartNotifications.NotifyAsync(
                        donorNotification, donor.DeviceToken,
                        new NotificationEventContext(
                            PushNotificationData.DonationRejected,
                            NotificationRecipientRelation.Donor,
                            NotificationPriority.Personal,
                            EventKey: $"donation_rejected:{donation.Id}",
                            NotificationsEnabled: donor.NotificationsEnabled,
                            PushTitle: "تحديث على تبرعك",
                            PushBody: "فيه تحديث على تبرعك، راجع التفاصيل داخل التطبيق."),
                        ct);
                }
            }

            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);

            // البث بعد الـcommit بس، وفشله ما يرجعش رفض اتحفظ:
            // الإشعار المحفوظ موجود وهيبان أول ما المتبرع يفتح التطبيق،
            // والـpush في الـoutbox هيتبعت من العامل الخلفي.
            try
            {
                if (donorNotification is not null)
                    await caseUpdateService.NotifyNotificationCreatedAsync(
                        donorNotification.UserId, donorNotification.Id,
                        donorNotification.Title, donorNotification.Message);

                // الطابور نقص واحد: العدد المجمّع عند الحكيم يتحدّث على طول
                if (reviewQueueNotifier is not null)
                    await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

                // المبلغ بيتبعت مع الحدث عشان الشريط الطاير يكتب «تعهدك بـ500 اترفض»
                await caseUpdateService.NotifyDonationRejectedAsync(
                    donation.CaseId, donation.Id, donation.RejectionReason, donation.DonorId, donation.Amount ?? 0);
            }
            catch
            {
                // الإشعار المحفوظ هو الأصل، والبث طرفي
            }

            return Result<bool>.Success(true, "تم رفض التعهد، والمبلغ رجع للمتبقي.");
        }
        catch (Exception ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<bool>.Failure($"Reject donation failed: {ex.Message}");
        }
    }
}
