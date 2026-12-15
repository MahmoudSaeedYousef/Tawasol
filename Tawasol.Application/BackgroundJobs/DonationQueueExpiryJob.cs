using Coravel.Invocable;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Features.Donations.Queue;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.BackgroundJobs;

// تحريك طوابير الدفع من الباك كل ١٥ ثانية: الدور المنتهي/المختفي
// بيتنقل للي بعده ويتبث، حتى لو الاتصال وقع. الطابور بيفك نفسه.
public class DonationQueueExpiryJob(
    IDonationQueueRepository queueRepository,
    DonationQueueCommandHandler queueHandler,
    ILogger<DonationQueueExpiryJob> logger) : IInvocable
{
    private const int CasesPerRun = 100;

    public async Task Invoke()
    {
        var caseIds = await queueRepository.ListCaseIdsWithLiveEntriesAsync(
            CasesPerRun, CancellationToken.None);
        foreach (var caseId in caseIds)
        {
            try
            {
                await queueHandler.MaintainCaseAsync(caseId, CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "فشل تحريك طابور دفع حالة {CaseId}", caseId);
            }
        }
    }
}
