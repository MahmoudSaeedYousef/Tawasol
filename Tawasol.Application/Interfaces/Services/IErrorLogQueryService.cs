using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Admin;

namespace Tawasol.Application.Interfaces.Services;

// قراءة سجل الأخطاء (التنفيذ في Infrastructure على جدول اللوج اللي Serilog بيكتب فيه).
public interface IErrorLogQueryService
{
    Task<PagedResult<ErrorLogDto>> GetAsync(
        int pageNumber,
        int pageSize,
        string? category,
        string? search,
        CancellationToken ct = default);
}
