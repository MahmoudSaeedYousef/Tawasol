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
    IFcmService fcmService,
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
            var item = await caseItemRepository.GetByIdAsync(request.CaseItemId, ct);
            if (item == null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("Case item not found.");
            }

            // 🚀 التعديل 2: تغيير شرط الحالة القديم؛ التحقق من أن هناك كميات متعهد بها تكفي للتسليم
            if (item.FulfilledAmount + request.DeliveredQuantity > item.PledgedAmount)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure($"الكمية المراد تسليمها أكبر من الكمية المتعهد بها حالياً. المتعهد به المتبقي: {item.PledgedAmount - item.FulfilledAmount}");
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

            // جلب التعهدات العينية المرتبطة بالبند واللي لسه مستنية أو مقبولة،
            // وترتيبها بالأقدم الأول عشان التوزيع يبدأ من أقدم تعهد.
            var pledges = (await inKindDonationRepository.GetByCaseItemIdAsync(request.CaseItemId, ct))
                .Where(d => d.Status == DonationStatus.Pending || d.Status == DonationStatus.Verified)
                .OrderBy(d => d.CreatedAt)
                .ThenBy(d => d.Id)
                .ToList();

            if (pledges.Count == 0)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("No active in-kind donation found for this item.");
            }

            // توزيع الكمية المسلّمة على التعهدات: كل تعهد بياخد اللي يكفي منه،
            // والباقي بيفضل على التعهدات اللي بعده زي ما هو.
            var allocations = new List<(InKindDonation Pledge, int Quantity)>();
            var remainingToDeliver = request.DeliveredQuantity;

            foreach (var pledge in pledges)
            {
                if (remainingToDeliver == 0) break;

                var take = Math.Min(remainingToDeliver, pledge.Quantity);
                if (take <= 0) continue;

                allocations.Add((pledge, take));
                remainingToDeliver -= take;
            }

            if (remainingToDeliver > 0)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure(
                    $"الكمية المسلّمة أكبر من إجمالي التعهدات المتاحة للبند. المتبقي بلا تعهد: {remainingToDeliver}");
            }

            // حفظ صورة إثبات التسليم ميدانياً
            var proofUrl = await fileService.SaveFileAsync(request.DeliveryPhoto.Stream, request.DeliveryPhoto.FileName, "deliveries", ct);

            // التعهد المعلّق مابيحجزش كمية، فتأكيد التسليم نفسه هو القبول: بنحجز
            // الجزء اللي بيتسلم دلوقتي بس. التعهد المقبول محجوز بالكامل من وقته،
            // فاللي بيتسلم منه بيتحسب في FulfilledAmount والباقي بيفضل محجوز.
            foreach (var (pledge, take) in allocations)
            {
                var fullyDelivered = take == pledge.Quantity;

                if (pledge.Status == DonationStatus.Pending)
                {
                    item.Pledge(take);
                    if (fullyDelivered)
                        pledge.Verify();
                }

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
            var researcher = await userRepository.GetByIdAsync(request.ConfirmedByUserId, ct);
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

            foreach (var (pledge, take) in allocations)
            {
                var donor = await userRepository.GetByIdAsync(pledge.DonorId, ct);
                if (donor == null) continue;

                // 10 نقاط عن كل وحدة تم تسليمها — من الخدمة الموحدة، والحركة
                // بتتسجل في سجل النقاط مرتبطة بالتعهد اللي اتسلم
                int pointsToAward = take * 10;
                await pointsService.AwardAsync(
                    donor.Id, pointsToAward, PointsTransactionReason.DeliveryConfirmed,
                    PointsReferenceType.InKindDonation, pledge.Id, ct);

                var title = "Delivery Confirmed!";
                var message = $"شكراً لك! تم تسليم ({take}) من تبرعك لـ '{item.Name}' إلى مستحقيها بنجاح. لقد حصلت على {pointsToAward} نقطة أثر!";

                var notification = new Notification(donor.Id, title, message, @case.Id);
                await notificationRepository.AddAsync(notification, ct);
                createdNotifications.Add(notification);

                if (!string.IsNullOrEmpty(donor.DeviceToken))
                {
                    await fcmService.SendNotificationAsync(donor.DeviceToken, title, message);
                }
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
                    createdNotification.Title, createdNotification.Message);
            }

            // حدث تسليم لكل تعهد بنصيبه من الكمية، عشان كل متعهد يشوف كميته
            foreach (var (pledge, take) in allocations)
            {
                await caseUpdateService.NotifyDeliveryConfirmedAsync(
                    @case.Id, item.Id, take, pledge.DonorId, item.Name);
            }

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