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

            // جلب حركات التعهد العيني المرتبطة بالعنصر والتي لم تُسلم بالكامل بعد
            var donations = await inKindDonationRepository.GetByCaseItemIdAsync(request.CaseItemId, ct);
            var donation = donations.FirstOrDefault(d => d.Status == DonationStatus.Pending || d.Status == DonationStatus.Verified);

            if (donation == null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("No active in-kind donation found for this item.");
            }

            // حفظ صورة إثبات التسليم ميدانياً
            var proofUrl = await fileService.SaveFileAsync(request.DeliveryPhoto.Stream, request.DeliveryPhoto.FileName, "deliveries", ct);

            // 🚀 التعهد المعلّق مابيحجزش كمية في البند، فتأكيد التسليم نفسه هو القبول:
            // بنحجز كمية التعهد قبل ما نسجّل التسليم، وإلا Fulfill هيرفض.
            if (donation.Status == DonationStatus.Pending)
            {
                item.Pledge(donation.Quantity);
                donation.Verify();
            }

            // 🚀 التعديل 3: تسليم الكمية المحددة داخل الـ Domain Entity
            item.Fulfill(request.DeliveredQuantity);
            caseItemRepository.Update(item);

            // تحديث حركة التبرع (لو شغالين بنظام الكميات جوه الـ Donation برضه)
            donation.MarkAsDelivered(proofUrl, locationVerificationSkipped); 
            inKindDonationRepository.Update(donation);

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

            // 🚀 التعديل 5: مكافأة المتبرع بنقاط طردية محسوبة بناءً على الكمية التي وصلت فعلياً للمستفيد
            var donor = await userRepository.GetByIdAsync(donation.DonorId, ct);
            Notification? createdNotification = null;
            if (donor != null)
            {
                // كمثال: 10 نقاط عن كل وحدة تم تسليمها
                int pointsToAward = request.DeliveredQuantity * 10; 
                donor.AddPoints(pointsToAward);
                await userRepository.UpdateAsync(donor);

                var title = "Delivery Confirmed!";
                var message = $"شكراً لك! تم تسليم ({request.DeliveredQuantity}) من تبرعك لـ '{item.Name}' إلى مستحقيها بنجاح. لقد حصلت على {pointsToAward} نقطة أثر!";

                Guid donorId = donor.Id;
                var notification = new Notification(donorId, title, message, @case.Id);
                await notificationRepository.AddAsync(notification, ct);
                createdNotification = notification;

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

            // البث بعد نجاح الـ commit فقط: الإشعار نفسه للتطبيق، وبعده حدث التسليم
            if (createdNotification != null)
            {
                await caseUpdateService.NotifyNotificationCreatedAsync(
                    createdNotification.UserId, createdNotification.Id,
                    createdNotification.Title, createdNotification.Message);
            }

            await caseUpdateService.NotifyDeliveryConfirmedAsync(
                @case.Id, item.Id, request.DeliveredQuantity, donation.DonorId, item.Name);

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