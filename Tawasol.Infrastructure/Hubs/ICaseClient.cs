using System.Threading.Tasks;
using Tawasol.Application.Common.Realtime;

namespace Tawasol.Infrastructure.Hubs
{
    public interface ICaseClient
    {
        // حدث واحد مُنمَّط: العميل بيفرّق بـ EventType جوه الغلاف
        Task ReceiveCaseEvent(CaseEventEnvelope envelope);
    }
}
