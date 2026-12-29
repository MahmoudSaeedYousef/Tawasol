using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Interfaces;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Features.Notifications.Templates;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Application.Features.Donations.Commands.ConfirmDelivery;


public class ConfirmDeliveryCommandHandler(
    IFileService fileService,
    IUnitOfWork unitOfWork,
    ICaseItemRepository caseItemRepository,
    ICaseRepository caseRepository,
    IInKindDonationRepository inKindDonationRepository,
    IUserRepository userRepository,
    INotificationRepository notificationRepository,
    ISmartNotificationService smartNotifications,
    IPointsService pointsService,
    ICaseUpdateService caseUpdateService,
    IOptions<LocationVerificationOptions> locationVerificationOptions,
    ISettingsService settingsService,
    ILogger<ConfirmDeliveryCommandHandler> logger,
    ICaseEventCollector caseEventCollector)
    : IRequestHandler<ConfirmDeliveryCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(ConfirmDeliveryCommand request, CancellationToken ct)
    {
        await unitOfWork.BeginTransactionAsync(ct);

        try
        {
            // قفل صف البند من أول الترانزاكشن: تسليمان متزامنان على نفس
            // البند بيتنفذوا واحد ورا التاني، فمفيش تسليم فوق المتعهد به
            // ولا نقاط مكررة على نفس الكمية.
            var item = await caseItemRepository.GetByIdForUpdateAsync(request.CaseItemId, ct);
            if (item == null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("Case item not found.");
            }

            // 🚀 التعديل 2: تغيير شرط الحالة القديم؛ التحقق من أن هناك كميات متعهد بها تكفي للتسليم
            if (item.FulfilledAmount + request.DeliveredQuantity > item.PledgedAmount)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure($"الكمية المراد تسليمها أكبر من الكمية المحجوزة بتعهدات مقبولة. المحجوز المتبقي: {item.ReservedAmount}");
            }

            var @case = await caseRepository.GetByIdAsync(item.CaseId, ct);
            if (@case == null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("Case not found.");
            }

            // الباحث يأكد التسليم في الحالات اللي هو شغال عليها بس (كتب عليها تقرير ميداني)، والحكيم دايمًا مسموح
            if (CaseAccess.IsResearcher(request.ConfirmedByRole)
                && !@case.VerificationReports.Any(r => r.ResearcherId == request.ConfirmedByUserId))
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure(CaseAccess.ForbiddenError, "غير مصرح لك بتأكيد التسليم في حالة لا تخصك.");
            }

            // Location Verification (GPS Match)
            var locationVerification = locationVerificationOptions.Value;
            var isGpsUnavailable = request.Latitude == 0 && request.Longitude == 0;
            // الفحص بقى متحكم فيه من إعدادات المدير في الداتابيز، وقيمة appsettings افتراضية لو الصف مش موجود
            var isLocationVerificationEnabled = await settingsService.GetBoolAsync(
                AppSettingKeys.DeliveryLocationVerificationEnabled,
                locationVerification.Enabled,
                ct);
            var locationVerificationSkipped = isLocationVerificationEnabled && @case.Location != null && isGpsUnavailable;

            if (locationVerificationSkipped)
            {
                // يتسجل في كل مرة: تخطي التحقق بسبب إحداثيات صفر لازم يبقى ظاهر للمراجعة
                logger.LogWarning(
                    "Delivery location verification skipped (GPS unavailable). CaseItemId: {CaseItemId}, UserId: {UserId}, Latitude: {Latitude}, Longitude: {Longitude}, SkippedAtUtc: {SkippedAtUtc}",
                    request.CaseItemId, request.ConfirmedByUserId, request.Latitude, request.Longitude, DateTimeOffset.UtcNow);
            }

            if (isLocationVerificationEnabled && @case.Location != null && !isGpsUnavailable)
            {
                var deliveryLocation = new Location(request.Latitude, request.Longitude);
                var distance = @case.Location.CalculateDistanceInMeters(deliveryLocation);

                if (distance > locationVerification.MaxDistanceMeters)
                {
                    await unitOfWork.RollbackTransactionAsync(ct);
                    return Result<bool>.Failure("يجب أن تكون في موقع الحالة لإتمام عملية التسليم.");
                }
            }

            // جلب تعهدات البند، والتوزيع نفسه قاعدة واحدة في الدومين
            // (PledgeAllocation): من الأقدم للأحدث، وكل تعهد بياخد اللي يكفي منه.
            var pledges = await inKindDonationRepository.GetByCaseItemIdAsync(request.CaseItemId, ct);
            var allocation = PledgeAllocation.Allocate(pledges, request.DeliveredQuantity);

            if (allocation.Status == PledgeAllocationStatus.NoActivePledges)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("مفيش تعهد مقبول على البند ده. التعهد المعلّق لازم الحكيم يقبله الأول قبل أي تسليم.");
            }

            if (allocation.Status == PledgeAllocationStatus.InsufficientQuantity)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure(
                    $"الكمية المسلّمة أكبر من إجمالي التعهدات المقبولة على البند. الزيادة عن المقبول: {allocation.Remaining}");
            }

            var allocations = allocation.Allocations;

            // قفل صفوف كل المستخدمين اللي رصيدهم هيتعدل في العملية دي
            // (عداد الباحث ونقاط المتبرعين) بترتيب Id ثابت: تسليمان
            // متزامنان على بندين مختلفين لنفس المستخدمين ما بيقفلوش
            // الصفوف بترتيب معكوس، فمفيش deadlock ومفيش تحديث بيضيع.
            var lockedUsers = new Dictionary<Guid, User?>();
            var userIdsToLock = allocations.Select(a => a.Pledge.DonorId)
                .Append(request.ConfirmedByUserId)
                .Distinct()
                .OrderBy(id => id);
            foreach (var userId in userIdsToLock)
                lockedUsers[userId] = await userRepository.GetByIdForUpdateAsync(userId, ct);

            // حفظ صورة إثبات التسليم ميدانياً
            var proofUrl = await fileService.SaveFileAsync(request.DeliveryPhoto.Stream, request.DeliveryPhoto.FileName, "deliveries", ct);

            // التوزيع على المقبول بس (PledgeAllocation): التعهد المعلّق
            // ما بيُسلَّمش ولا بيُقبل ضمنيًا أبدًا. المقبول محجوز بالكامل
            // من وقت قبوله، فاللي بيتسلم منه بيتحسب في FulfilledAmount
            // والباقي بيفضل محجوز.
            foreach (var allocated in allocations)
            {
                var pledge = allocated.Pledge;
                var take = allocated.Quantity;
                var fullyDelivered = take == pledge.Quantity;

                if (fullyDelivered)
                {
                    pledge.MarkAsDelivered(proofUrl, locationVerificationSkipped);
                }
                else
                {
                    // التعهد بيتقسم: الجزء اللي اتسلم بيتسجل دلوقتي، والباقي بيفضل
                    // على نفس التعهد مستني التسليم اللي بعده.
                    pledge.Quantity -= take;
                }

                inKindDonationRepository.Update(pledge);
            }

            // تسليم الكمية المحددة داخل الـ Domain Entity
            item.Fulfill(request.DeliveredQuantity);
            caseItemRepository.Update(item);

            // تحديث سجل الباحث الميداني والعدادات الخاصة به
            var researcher = lockedUsers.GetValueOrDefault(request.ConfirmedByUserId);
            if (researcher != null)
            {
                researcher.IncrementVerifiedDeliveries();
                await userRepository.UpdateAsync(researcher);
            }

            // 🚀 التعديل 4: فحص اكتمال الحالة بناءً على تسليم كميات العناصر بالكامل
            var allItems = await caseItemRepository.GetAllAsync(i => i.CaseId == @case.Id, ct);
            bool allItemsDelivered = allItems.All(i => i.Status == CaseItemStatus.Delivered);

            if (allItemsDelivered)
            {
                @case.TransitionTo(CaseStatus.Fulfilled, actorId: null);
                caseRepository.Update(@case);
            }

            // 🚀 التعديل 5: مكافأة كل متعهد بنقاط على الجزء اللي وصل منه فعلاً
            // للمستفيد، مش الكمية كلها لمتعهد واحد.
            var createdNotifications = new List<Notification>();

            foreach (var allocated in allocations)
            {
                var pledge = allocated.Pledge;
                var take = allocated.Quantity;
                var donor = lockedUsers.GetValueOrDefault(pledge.DonorId);
                if (donor == null) continue;

                // 10 نقاط عن كل وحدة تم تسليمها — من الخدمة الموحدة، والحركة
                // بتتسجل في سجل النقاط مرتبطة بالتعهد اللي اتسلم
                int pointsToAward = take * 10;
                await pointsService.AwardAsync(
                    donor.Id, pointsToAward, PointsTransactionReason.DeliveryConfirmed,
                    PointsReferenceType.InKindDonation, pledge.Id, ct);

                var text = NotificationTemplates.DeliveryConfirmed(
                    donor.PreferredLanguage, take, item.Name, pointsToAward);

                var notification = new Notification(donor.Id, text.Title, text.Message, @case.Id);
                await notificationRepository.AddAsync(notification, ct);
                createdNotifications.Add(notification);

                // تسليمات متعددة لنفس المتعهد والحالة بتتجمع في ملخص
                // واحد بدل push لكل جزء، بقرار المحرك.
                await smartNotifications.NotifyAsync(notification, donor.DeviceToken,
                    new NotificationEventContext(
                        PushNotificationData.DeliveryConfirmed,
                        NotificationRecipientRelation.Pledger,
                        NotificationPriority.Personal,
                        EventKey: $"{PushNotificationData.DeliveryConfirmed}:{pledge.Id}:{donor.Id}",
                        SurfaceKey: $"result:{pledge.Id}",
                        NotificationsEnabled: donor.NotificationsEnabled,
                        Language: donor.PreferredLanguage), ct);
            }

            // تفاصيل مش واضحة من تغيير الكيان لوحده: الكمية المسلّمة في الحركة دي واسم البند
            caseEventCollector.Add(new CaseEvent(
                @case.Id,
                CaseEventTypes.DeliveryConfirmed,
                $"تم تأكيد تسليم {request.DeliveredQuantity} من بند «{item.Name}».",
                entityType: CaseEventEntities.CaseItem,
                entityId: item.Id));

            await unitOfWork.CommitTransactionAsync(ct);

            // البث بعد نجاح الـ commit فقط: الإشعارات نفسها للتطبيق، وبعدها أحداث التسليم
            foreach (var createdNotification in createdNotifications)
            {
                await caseUpdateService.NotifyNotificationCreatedAsync(
                    createdNotification.UserId, createdNotification.Id,
                    createdNotification.Title, createdNotification.Message,
                createdNotification.Type, createdNotification.EventKey,
                createdNotification.SurfaceKey, createdNotification.CaseId);
            }

            // حدث تسليم لكل تعهد بنصيبه من الكمية، عشان كل متعهد يشوف كميته
            foreach (var allocated in allocations)
            {
                await caseUpdateService.NotifyDeliveryConfirmedAsync(
                    @case.Id, item.Id, allocated.Quantity, allocated.Pledge.DonorId, item.Name,
                    allocated.Pledge.Id);
            }

            // نقاط التسليم غيّرت رصيد/مستوى كل متعهد وصل منه جزء
            foreach (var donorId in allocations.Select(a => a.Pledge.DonorId).Distinct())
                await caseUpdateService.NotifyPointsUpdatedAsync(donorId);

            // اكتمال الحالة (لو حصل) ثم إحصائيات القرية
            if (allItemsDelivered)
            {
                await caseUpdateService.NotifyCaseFulfilledAsync(
                    @case.Id, @case.FulfilledAt ?? DateTime.UtcNow, @case.Title);
            }

            await caseUpdateService.NotifyVillageStatsUpdatedAsync();

            return Result<bool>.Success(true, "Delivery confirmed successfully.");
        }
        catch (Exception ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<bool>.Failure(ex.Message);
        }
    }
}