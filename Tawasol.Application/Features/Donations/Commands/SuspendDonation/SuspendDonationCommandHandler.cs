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

namespace Tawasol.Application.Features.Donations.Commands.SuspendDonation;

public class SuspendDonationCommandHandler(
    IDonationRepository donationRepository,
    IUserRepository userRepository,
    INotificationRepository notificationRepository,
    ISmartNotificationService smartNotifications,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    IReviewQueueNotifier? reviewQueueNotifier = null)
    : IRequestHandler<SuspendDonationCommand, Result<bool>>
{
    public const string ReasonRequired = "SUSPENSION_REASON_REQUIRED";
    public const string NotPending = "DONATION_NOT_PENDING";

    public async Task<Result<bool>> Handle(SuspendDonationCommand request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result<bool>.Failure(
                ReasonRequired, "سبب تعليق عملية الدفع والناقص المطلوب لازم يتكتبوا.");

        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var donation = await donationRepository.GetByIdForUpdateAsync(request.DonationId, ct);
            if (donation == null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("التبرع مش موجود.");
            }

            try
            {
                donation.Suspend(request.Reason, DateTime.UtcNow);
            }
            catch (DomainException ex)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure(NotPending, ex.Message);
            }

            // إبلاغ المتبرع بالناقص: إشعار محفوظ بالسبب كامل،
            // والـpush عام. الضيف مالوش حساب وبيشوف التعليق
            // والناقص في متابعة التبرع بالكود.
            Notification? donorNotification = null;
            User? donor = null;
            if (donation.DonorId.HasValue)
            {
                donor = await userRepository.GetByIdAsync(donation.DonorId.Value, ct);
                if (donor is not null)
                {
                    var text = NotificationTemplates.DonationSuspended(
                        donor.PreferredLanguage, donation.SuspensionReason,
                        Donation.CompletionWindowHours);
                    donorNotification = new Notification(
                        donor.Id, text.Title, text.Message, donation.CaseId);
                    await notificationRepository.AddAsync(donorNotification, ct);

                    await smartNotifications.NotifyAsync(
                        donorNotification, donor.DeviceToken,
                        new NotificationEventContext(
                            PushNotificationData.DonationSuspended,
                            NotificationRecipientRelation.Donor,
                            NotificationPriority.Personal,
                            EventKey: $"donation_suspended:{donation.Id}:{donation.SuspendedAtUtc:O}",
                            SurfaceKey: $"confirm:{donation.Id}",
                            ExpiresAtUtc: donation.CompletionDeadlineUtc,
                            NotificationsEnabled: donor.NotificationsEnabled,
                            Language: donor.PreferredLanguage),
                        ct);
                }
            }

            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);

            try
            {
                if (donorNotification is not null)
                    await caseUpdateService.NotifyNotificationCreatedAsync(
                        donorNotification.UserId, donorNotification.Id,
                        donorNotification.Title, donorNotification.Message,
                        donorNotification.Type, donorNotification.EventKey,
                        donorNotification.SurfaceKey, donorNotification.CaseId);

                // إشارة لحظية بالتعليق للحكيم وصاحب الطلب ومتابع الكود:
                // من غيرها المتبرع الفاتح ما يشوفش التعليق غير بعد
                // تسجيل خروج ودخول، وشاشة مراجعة حكيم تاني ما تتحدّثش.
                await caseUpdateService.NotifyDonationSuspendedAsync(
                    donation.CaseId, donation.Id, donation.DonorId);

                if (reviewQueueNotifier is not null)
                    await reviewQueueNotifier.RefreshHakimQueueAsync(ct);
            }
            catch
            {
                // الإشعار المحفوظ هو الأصل، والبث طرفي
            }

            return Result<bool>.Success(true,
                "اتعلّقت عملية الدفع واتبلغ المتبرع بالناقص. المبلغ يفضل محجوز لحد قرارك.");
        }
        catch (Exception ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<bool>.Failure($"Suspend donation failed: {ex.Message}");
        }
    }
}
