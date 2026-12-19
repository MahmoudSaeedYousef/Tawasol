using MediatR;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Notifications.Decision;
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
    ISmartNotificationService smartNotifications,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    IReviewQueueNotifier? reviewQueueNotifier = null,
    IDonationQueueRepository? queueRepository = null)
    : IRequestHandler<RejectDonationCommand, Result<bool>>
{
    public const string ReasonRequired = "REJECTION_REASON_REQUIRED";

    public async Task<Result<bool>> Handle(RejectDonationCommand request, CancellationToken ct)
    {
        // رفض الإيصال نهائي وبسبب مكتوب إلزامي (قرار 10)،
        // والقابل للإصلاح بيروح للتعليق مش للرفض
        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result<bool>.Failure(
                ReasonRequired, "سبب رفض طلب الدفع لازم يتكتب.");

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
                // الرفض مسموح للتبرع المعلّق بس، ومش بيلمس مبلغ الحالة المجمّع.
                // رفض فائض مستني قرار بيتسجل كمصيره، ورفض التعهد اللي
                // كان قافل حالة بيفتحها تاني تحت زي ما هو.
                donation.ResolveSurplusByHakim(accepted: false, DateTime.UtcNow);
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
            Case? reopenedCase = null;
            var pendingAfterReject = 0m;
            DonationQueueRules.NormalizeResult? queueNormalized = null;
            var audienceNotifications = new List<Notification>();
            if (donation.CaseId.HasValue)
            {
                var @case = await caseRepository.GetByIdForUpdateAsync(donation.CaseId.Value, ct);
                if (@case is not null)
                {
                    var pledged = await donationRepository.SumPendingByCaseAsync(@case.Id, ct);
                    var remainingBefore = @case.TargetAmount - @case.CollectedAmount - pledged;
                    @case.SetPledgedAmount(pledged);
                    @case.ReleasePledge(donation.Amount ?? 0);
                    pendingAfterReject = Math.Max(0m, pledged - (donation.Amount ?? 0));
                    var remainingAfter = DonationQueueRules.Remaining(@case, pendingAfterReject);

                    // التعهد اللي كان قافل الحالة اترفض فاتفتحت تاني:
                    // الطابور بيتحرك (دور للي مستني أو فك لو فوق
                    // العتبة) وجمهور الطابور بيتبالغ تحت.
                    if (queueRepository is not null)
                    {
                        var entries = await queueRepository.ListLiveByCaseAsync(@case.Id, ct);
                        queueNormalized = DonationQueueRules.Normalize(
                            @case, pendingAfterReject, entries, DateTime.UtcNow);
                    }

                    if (remainingBefore <= 0 && remainingAfter > 0
                        && @case.Status == CaseStatus.Published)
                        reopenedCase = @case;
                }
            }

            // إبلاغ جمهور طابور الحالة بإعادة الفتح عبر محرك
            // الإشعارات الذكي وقواعده (سقف وهدوء وتجميع): اللي كان
            // واقف في الطابور أو فاته الدور يعرف إن له فرصة تانية.
            // الجمهور محفوظ من صفوف الطابور لغرض الإبلاغ ده بس.
            if (reopenedCase is not null && queueRepository is not null)
            {
                var audienceIds = await queueRepository.GetAudienceDonorIdsAsync(reopenedCase.Id, ct);
                foreach (var audienceId in audienceIds.Where(id => id != donation.DonorId))
                {
                    var audienceUser = await userRepository.GetByIdAsync(audienceId, ct);
                    if (audienceUser is null)
                        continue;
                    var text = NotificationTemplates.CaseReopened(
                        audienceUser.PreferredLanguage, reopenedCase.Title);
                    var notification = new Notification(
                        audienceUser.Id, text.Title, text.Message, reopenedCase.Id);
                    await notificationRepository.AddAsync(notification, ct);
                    audienceNotifications.Add(notification);

                    await smartNotifications.NotifyAsync(
                        notification, audienceUser.DeviceToken,
                        new NotificationEventContext(
                            PushNotificationData.CaseReopened,
                            NotificationRecipientRelation.Follower,
                            NotificationPriority.Social,
                            EventKey: $"case_reopened:{donation.Id}:{reopenedCase.Id}",
                            ExpiresAtUtc: DateTime.UtcNow.AddHours(24),
                            NotificationsEnabled: audienceUser.NotificationsEnabled,
                            IsExplicitFollower: true,
                            Language: audienceUser.PreferredLanguage,
                            SurfaceKey: $"case_reopened:{reopenedCase.Id}"),
                        ct);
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
                            Language: donor.PreferredLanguage),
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
                        donorNotification.Title, donorNotification.Message,
                        donorNotification.Type, donorNotification.EventKey,
                        donorNotification.SurfaceKey, donorNotification.CaseId);

                // الطابور نقص واحد: العدد المجمّع عند الحكيم يتحدّث على طول
                if (reviewQueueNotifier is not null)
                    await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

                // المبلغ بيتبعت مع الحدث عشان الشريط الطاير يكتب «تعهدك بـ500 اترفض»
                await caseUpdateService.NotifyDonationRejectedAsync(
                    donation.CaseId, donation.Id, donation.RejectionReason, donation.DonorId, donation.Amount ?? 0);

                foreach (var notification in audienceNotifications)
                    await caseUpdateService.NotifyNotificationCreatedAsync(
                        notification.UserId, notification.Id, notification.Title,
                        notification.Message, notification.Type, notification.EventKey,
                        notification.SurfaceKey, notification.CaseId);

                if (reopenedCase is not null && queueNormalized is not null)
                    await DonationQueueRules.PublishAsync(caseUpdateService,
                        DonationQueueRules.BuildBroadcast(
                            reopenedCase, pendingAfterReject, queueNormalized.Live, "case_reopened"),
                        queueNormalized.NewlyActivated);
            }
            catch
            {
                // الإشعار المحفوظ هو الأصل، والبث طرفي
            }

            return Result<bool>.Success(true, "اترفض طلب الدفع نهائيًا، والمبلغ رجع للمتبقي.");
        }
        catch (Exception ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<bool>.Failure($"Reject donation failed: {ex.Message}");
        }
    }
}
