using Tawasol.Domain.Entities;

namespace Tawasol.Application.Interfaces.Services;

// بيتجمع فيه أي حدث تفاصيله مش واضحة من تغيير الكيان لوحده (سبب الرفض، الكمية، صورة التسليم).
// الـSaveChanges بياخده ويسجله مع باقي الأحداث في نفس الحفظ.
public interface ICaseEventCollector
{
    void Add(CaseEvent caseEvent);
    IReadOnlyList<CaseEvent> TakeAll();
}
