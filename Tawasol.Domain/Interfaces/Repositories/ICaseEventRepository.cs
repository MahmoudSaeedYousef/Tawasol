using Tawasol.Domain.Entities;

namespace Tawasol.Domain.Interfaces.Repositories;

public interface ICaseEventRepository
{
    // سجل الحالة صفحة بصفحة، الأحدث الأول
    Task<(IReadOnlyList<CaseEvent> Events, int TotalCount)> GetTimelineAsync(
        Guid caseId,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);
}
