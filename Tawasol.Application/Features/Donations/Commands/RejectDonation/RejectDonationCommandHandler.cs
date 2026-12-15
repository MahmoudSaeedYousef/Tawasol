using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Features.Notifications.Templates;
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
    IFcmService fcmService,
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
                    var text = NotificationTemplates.DonationRejected(
                        donor.PreferredLanguage, donation.RejectionReason);
                    donorNotification = new Notification(
                        donor.Id, text.Title, text.Message, donation.CaseId);
                    await notificationRepository.AddAsync(donorNotification, ct);
                }
            }

            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);

            // الـpush والبث بعد الـcommit بس، وفشلهم ما يرجعش رفض اتحفظ:
            // الإشعار المحفوظ موجود وهيبان أول ما المتبرع يفتح التطبيق.
            if (donorNotification is not null && donor is not null)
            {
                try
                {
                    if (smartNotifications is not null)
                    {
                        // بقرار المحرك وتفضيلات المتبرع: كتم الشخصي
                        // أو الهدوء أو الملخص بيحكموه، ونص القفل
                        // عام من غير سبب ولا مبلغ.
                        await smartNotifications.NotifyAsync(
                            donorNotification, donor.DeviceToken,
                            new NotificationEventContext(
                                PushNotificationData.DonationRejected,
                                NotificationRecipientRelation.Donor,
                                NotificationPriority.Personal,
                                EventKey: $"{PushNotificationData.DonationRejected}:{donation.Id}",
                                NotificationsEnabled: donor.NotificationsEnabled,
                        Language: donor.PreferredLanguage),
                            ct);
                    }
                    else if (!string.IsNullOrEmpty(donor.DeviceToken))
                    {
                        var lockScreen = NotificationTemplates.LockScreen(
                            PushNotificationData.DonationRejected,
                            donor.PreferredLanguage);
                        await fcmService.SendNotificationAsync(
                            donor.DeviceToken,
                            lockScreen.Title,
                            lockScreen.Message,
                            PushNotificationData.For(
                                donorNotification, PushNotificationData.DonationRejected));
                    }

                    await caseUpdateService.NotifyNotificationCreatedAsync(
                        donorNotification.UserId, donorNotification.Id,
                        donorNotification.Title, donorNotification.Message);
                }
                catch
                {
                    // الإشعار المحفوظ هو الأصل، والتنبيه طرفي
                }
            }

            // الطابور نقص واحد: العدد المجمّع عند الحكيم يتحدّث على طول
            if (reviewQueueNotifier is not null)
                await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

            // المبلغ بيتبعت مع الحدث عشان الشريط الطاير يكتب «تعهدك بـ500 اترفض»
            await caseUpdateService.NotifyDonationRejectedAsync(
                donation.CaseId, donation.Id, donation.RejectionReason, donation.DonorId, donation.Amount ?? 0);

            return Result<bool>.Success(true, "تم رفض التعهد، والمبلغ رجع للمتبقي.");
        }
        catch (Exception ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<bool>.Failure($"Reject donation failed: {ex.Message}");
        }
    }
}
