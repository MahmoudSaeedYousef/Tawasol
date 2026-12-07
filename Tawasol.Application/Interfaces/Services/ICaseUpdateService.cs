using System;
using System.Threading.Tasks;
using Tawasol.Application.Common.Realtime;

namespace Tawasol.Application.Interfaces.Services
{
    public interface ICaseUpdateService
    {
        // القناة الوحيدة للبث: غلاف + مجموعات مستهدفة
        Task PublishAsync(CaseEventEnvelope envelope, params string[] groups);
        Task NotifyCaseClosedAsync(Guid caseId);
        Task NotifyPledgeCreatedAsync(Guid caseId, Guid itemId, Guid donorId);
        Task NotifyPledgeCancelledAsync(Guid caseId, Guid itemId, Guid donorId);
        Task NotifyVillageStatsUpdatedAsync();
    }
}
