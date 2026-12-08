using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Services;

// مخزن مؤقت في نطاق الطلب: الهاندلر بيحط فيه الحدث، والـSaveChanges بيفرّغه.
public sealed class CaseEventCollector : ICaseEventCollector
{
    private readonly List<CaseEvent> _events = [];

    public void Add(CaseEvent caseEvent)
    {
        if (caseEvent != null) _events.Add(caseEvent);
    }

    public IReadOnlyList<CaseEvent> TakeAll()
    {
        if (_events.Count == 0) return Array.Empty<CaseEvent>();

        var taken = _events.ToList();
        _events.Clear();
        return taken;
    }
}
