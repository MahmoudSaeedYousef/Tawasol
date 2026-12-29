using MediatR;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Features.Notifications.Templates;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories; // تأكد من الـ Namespaces الحالية عندك

namespace Tawasol.Application.Features.Donations.Commands.VerifyDonation;

public class VerifyDonationCommandHandler(
    IDonationRepository donationRepository,       // ⚡ استبدلنا ريبوزيتوري الترانزأكشن بالـ Donation
    ITransactionRepository transactionRepository, // ⚡ لتوثيق الأثر المحاسبي الجديد
    ICaseRepository caseRepository,
    IWalletRepository walletRepository,
    IUserRepository userRepository,
    INotificationRepository notificationRepository,
    ISmartNotificationService smartNotifications,
    IUnitOfWork unitOfWork,
    IPointsService pointsService,
    ICaseUpdateService caseUpdateService,
    IReviewQueueNotifier? reviewQueueNotifier = null,
    IDonationQueueRepository? queueRepository = null)
    : IRequestHandler<VerifyDonationCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(VerifyDonationCommand request, CancellationToken ct)
    {
        // 🔐 فتح خط أمان داتابيز (Database Transaction) لضمان اتساق البيانات المالية
        await unitOfWork.BeginTransactionAsync(ct);

        try
        {
            // 1. جلب طلب التبرع المالي الأساسي المعلق — بقفل صف، عشان اعتمادين
            // متزامنين لنفس التبرع ما يعدّوهوش الاتنين: التاني بيستنى الأول يخلّص،
            // وبعدها بيلاقي الحالة Verified و Verify() بترفض.
            var donation = await donationRepository.GetByIdForUpdateAsync(request.DonationId, ct);

            if (donation == null)
                return Result<bool>.Failure("Donation not found.");

            if (donation.Type != DonationType.Financial)
                return Result<bool>.Failure("Only financial donations can be verified through this fund flow.");

            // 2. الحالة الأول (بقفل صف) وفحص تجاوز الهدف قبل أي اعتماد:
            // تعهد قديم اتعمل قبل حجز الضيف ممكن يعدّي الهدف لو اتعتمد،
            // فالاعتماد بيترفض والمبلغ يفضل معلّق لحد ما الحكيم يرفضه أو
            // يتصرف في الفائض بقرار صريح.
            Case? @case = null;
            var pledgedBeforeVerify = 0m;
            DonationQueueRules.NormalizeResult? queueNormalized = null;
            var pendingAfterVerify = 0m;
            if (donation.CaseId.HasValue)
            {
                @case = await caseRepository.GetByIdForUpdateAsync(donation.CaseId.Value, ct);

                if (@case is not null && @case.TargetAmount > 0
                    && @case.CollectedAmount + (donation.Amount ?? 0) > @case.TargetAmount)
                {
                    await unitOfWork.RollbackTransactionAsync(ct);
                    return Result<bool>.Failure(
                        $"المبلغ أكبر من المتبقي على الحالة ({Math.Max(0, @case.TargetAmount - @case.CollectedAmount)}).");
                }

                // المتعهد بيه بيتزامن من التبرعات المعلقة (مسجل وضيف) قبل
                // النقل للمستلم، عشان حجز قديم مش في العمود مايتاكلش من
                // تعهدات غيره.
                if (@case is not null)
                {
                    var pledged = await donationRepository.SumPendingByCaseAsync(@case.Id, ct);
                    pledgedBeforeVerify = pledged;
                    @case.SetPledgedAmount(pledged);
                }
            }

            // 3. اعتماد التبرع وتغيير حالته لـ مستلم/مؤكد
            // فائض مستني قرار واعتماد الحكيم = قبوله كتبرع عام
            // بنفس الإيصال وكود الدفع، ومصيره بيتسجل قبل الاعتماد.
            donation.ResolveSurplusByHakim(accepted: true, DateTime.UtcNow);
            donation.Verify(); // ⚡ دي بتخلي الـ Status = DonationStatus.Verified أو Delivered حسب البيزنس بتاعك

            // 4. تحديث قيمة المبالغ المجمعة للحالة الإنسانية (إن وُجدت)
            decimal collectedAmount = 0;
            Case? fulfilledCase = null;
            // عنوان الحالة بيتبعت مع حدث التبرع عشان الشريط الطاير
            string? caseTitle = null;
            if (donation.CaseId.HasValue)
            {
                caseTitle = @case?.Title;
                var wasFulfilled = @case?.Status == CaseStatus.Fulfilled;

                // المبلغ بيتنقل من المتعهد بيه للمستلم، ولو المستلم وصل الهدف
                // الحالة بتبقى Fulfilled. تبرع الضيف محجوز في المتعهد بيه زي
                // المسجل، فبيتنقل بنفس الطريقة ومايتحسبش مرتين في المتبقي.
                @case?.ConfirmPledge(donation.Amount ?? 0);
                collectedAmount = @case?.CollectedAmount ?? 0;

                // التحصيل لما يوصل الهدف بيخلّي الحالة Fulfilled، والحدث بيتبعت بعد الـ commit
                if (@case is not null && !wasFulfilled && @case.Status == CaseStatus.Fulfilled)
                    fulfilledCase = @case;
            }

            // 5. إيداع الأموال في الخزنة اللي الغرض بيحددها: الزكاة لخزنة الزكاة
            // دايماً، والصدقة على حالة لخزنة الحالات، وصدقة من غير حالة لخزنة
            // الصدقة، والتشغيل لخزنة التشغيل. الاختيار في الدومين مش هنا.
            var category = donation.RequiredWallet();
            // قفل صف الخزنة قبل الإيداع: ترتيب الأقفال ثابت في المسار ده
            // (تبرع ثم حالة ثم خزنة ثم مستخدم النقاط) فمفيش deadlock،
            // واعتمادان لنفس الخزنة ما بيضيعش واحد منهم من الرصيد.
            var wallet = await walletRepository.GetByCategoryForUpdateAsync(category, ct);
            
            if (wallet == null)
            {
                wallet = new Wallet(category);
                await walletRepository.AddAsync(wallet, ct);
            }
            
            wallet.Deposit(donation.Amount ?? 0);

            // 6. ⚡ الأثر المحاسبي الجديد: كاريشن سطر في دفتر الأستاذ الصامت (Ledger Entry)
            var ledgerEntry = new Transaction(
                walletId: wallet.Id,
                amount: donation.Amount ?? 0,
                type: TransactionType.Credit, // حركة إيداع
                description: $"تأكيد تبرع مالي رقم {donation.Id} - كود المتبرع {donation.DonorId}"
            );
            await transactionRepository.AddAsync(ledgerEntry, ct);
            
            // 7. نظام المكافآت (Gamification) والتنبيهات للمتبرع
            // تبرع الضيف مالوش حساب: مفيش نقاط ولا إشعار للمتبرع، بس تأكيد التحويل نفسه
            var donor = donation.DonorId.HasValue
                ? await userRepository.GetByIdAsync(donation.DonorId.Value, ct)
                : null;
            Notification? createdNotification = null;
            var pointsAwarded = false;
            if (donor != null)
            {
                // 1 نقطة لكل 10 جنيه تبرع — من الخدمة الموحدة، والحركة بتتسجل
                // في سجل النقاط مرتبطة بالتبرع
                int points = (int)((donation.Amount ?? 0) / 10);
                if (points > 0)
                {
                    pointsAwarded = await pointsService.AwardAsync(
                        donor.Id, points, PointsTransactionReason.FinancialDonationVerified,
                        PointsReferenceType.Donation, donation.Id, ct);
                }

                // تسجيل الإشعار في الأرشيف المحلي للتطبيق
                var text = NotificationTemplates.DonationVerified(
                    donor.PreferredLanguage, donation.Amount, points);

                var notification = new Notification(donor.Id, text.Title, text.Message, donation.CaseId);
                await notificationRepository.AddAsync(notification, ct);
                createdNotification = notification;

                // القرار قبل أي إرسال: المحرك يحكم الـpush، والمحفوظ ثابت.
                await smartNotifications.NotifyAsync(notification, donor.DeviceToken,
                    new NotificationEventContext(
                        PushNotificationData.DonationVerified,
                        NotificationRecipientRelation.Donor,
                        NotificationPriority.Personal,
                        EventKey: $"{PushNotificationData.DonationVerified}:{donation.Id}",
                        SurfaceKey: $"result:{donation.Id}",
                        NotificationsEnabled: donor.NotificationsEnabled,
                        Language: donor.PreferredLanguage), ct);
            }

            // طابور الدفع بعد التأكيد: لو الحالة اكتملت نهائياً
            // الطابور بيتفك والمستنيين يعرفوا ويتوجّهوا لحالة تانية،
            // ولو لسه فيها متبقي الدور بيتنقل للي مستني.
            if (@case is not null && queueRepository is not null)
            {
                pendingAfterVerify = Math.Max(0m, pledgedBeforeVerify - (donation.Amount ?? 0));
                var entries = await queueRepository.ListLiveByCaseAsync(@case.Id, ct);
                queueNormalized = DonationQueueRules.Normalize(
                    @case, pendingAfterVerify, entries, DateTime.UtcNow);
            }

            // 🏁 اعتماد وحفظ كل العمليات دي في الداتابيز كـ كتلة واحدة
            await unitOfWork.CommitTransactionAsync(ct);

            // البث بعد نجاح الـ commit فقط: الإشعار نفسه للتطبيق، وبعده الحدث المالي
            if (createdNotification != null)
            {
                await caseUpdateService.NotifyNotificationCreatedAsync(
                    createdNotification.UserId, createdNotification.Id,
                    createdNotification.Title, createdNotification.Message,
                createdNotification.Type, createdNotification.EventKey,
                createdNotification.SurfaceKey, createdNotification.CaseId);
            }

            await caseUpdateService.NotifyDonationVerifiedAsync(
                donation.CaseId, donation.Id, donation.Amount ?? 0, collectedAmount, donation.DonorId,
                donor?.FullName, caseTitle);

            // النقاط والمستوى اتغيروا: بروفايل المتبرع المفتوح يعيد الجلب
            if (pointsAwarded && donor != null)
                await caseUpdateService.NotifyPointsUpdatedAsync(donor.Id);

            // الحالة اللي اكتملت بالتحصيل: نفس حدث الاكتمال اللي بيتبعت من التسليم
            if (fulfilledCase is not null)
            {
                await caseUpdateService.NotifyCaseFulfilledAsync(
                    fulfilledCase.Id, fulfilledCase.FulfilledAt ?? DateTime.UtcNow, fulfilledCase.Title);
            }

            if (@case is not null && queueNormalized is not null && queueNormalized.Changed)
            {
                var suggested = @case.Status == CaseStatus.Fulfilled
                    ? await caseRepository.GetSuggestedOpenCaseAsync(@case.Id, ct)
                    : null;
                await DonationQueueRules.PublishAsync(caseUpdateService,
                    DonationQueueRules.BuildBroadcast(
                        @case, pendingAfterVerify, queueNormalized.Live,
                        "payment_confirmed", suggested,
                        @case.Status == CaseStatus.Fulfilled
                            ? "الحكيم أكّد الدفع والحالة اكتملت نهائياً. تقدر تكمل على حالة تانية مقترحة."
                            : "الحكيم أكّد دفعاً على الحالة، وطابور الدفع اتحدّث."),
                    queueNormalized.NewlyActivated);
            }

            await caseUpdateService.NotifyVillageStatsUpdatedAsync();

            // التبرع خرج من طابور الحكيم: العدد المجمّع يتحدّث على طول
            if (reviewQueueNotifier is not null)
                await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

            return Result<bool>.Success(true, "Donation verified, ledger entry recorded, and funds allocated successfully.");
        }
        catch (Exception ex)
        {
            // 🚨 حزام الأمان: لو سطر واحد فشل (مثلاً الـ Firebase هنج)، ارجع في كل العمليات المالية وماتبوظش الحسابات
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<bool>.Failure($"Verification failed: {ex.Message}");
        }
    }
}