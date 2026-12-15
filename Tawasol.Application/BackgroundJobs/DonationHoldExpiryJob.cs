using Coravel.Invocable;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.BackgroundJobs;

// انتهاء حجوزات مبلغ التبرع: كل دقيقة بيحرر اللي مهلته عدّت ويبث
// الحضور الجديد، عشان المبلغ يرجع متاح قدام الكل من غير ما حد
// يستنى. الحساب نفسه بيستثني المنتهي حتى قبل الجوب، فالجوب مسؤول
// عن التعليم والبث بس، ولو وقع الـGET presence بيصلّح الصورة.
public class DonationHoldExpiryJob(
    IDonationHoldRepository holdRepository,
    ICaseRepository caseRepository,
    IDonationRepository donationRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    ILogger<DonationHoldExpiryJob> logger,
    TimeProvider? timeProvider = null) : IInvocable
{
    private const int CasesPerRun = 100;

    public async Task Invoke()
    {
        var now = (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        var caseIds = await holdRepository.ListCaseIdsWithExpiredActiveHoldsAsync(
            now, CasesPerRun, CancellationToken.None);

        foreach (var caseId in caseIds)
        {
            // كل حالة لوحدها تحت قفل صفها: فشل واحدة مايوقفش الباقي،
            // وحجز اتحوّل/اتمدد في نفس اللحظة بيتحسم بالقفل.
            try
            {
                await ExpireCaseHoldsAsync(caseId, now);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "فشل تحرير حجوزات منتهية لحالة {CaseId}", caseId);
            }
        }
    }

    private async Task ExpireCaseHoldsAsync(Guid caseId, DateTime now)
    {
        var ct = CancellationToken.None;
        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var @case = await caseRepository.GetByIdForUpdateAsync(caseId, ct);
            if (@case is null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return;
            }

            var holds = await holdRepository.ListActiveByCaseAsync(caseId, ct);
            var changed = DonationHoldPresence.ExpireStale(holds, now);
            if (!changed)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return;
            }

            var pending = await donationRepository.SumPendingByCaseAsync(caseId, ct);
            var presence = DonationHoldPresence.From(@case, pending, holds, now);

            await unitOfWork.CommitTransactionAsync(ct);
            await DonationHoldPresence.PublishAsync(caseUpdateService, presence);
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
    }
}
