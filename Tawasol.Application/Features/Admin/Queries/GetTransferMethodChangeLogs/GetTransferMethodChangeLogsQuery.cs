using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Settings;

namespace Tawasol.Application.Features.Admin.Queries.GetTransferMethodChangeLogs;

// سجل تغييرات طرق التحويل للحكيم: الأحدث الأول، بعدد محدود.
public record GetTransferMethodChangeLogsQuery(int Take = 100)
    : IRequest<Result<List<TransferMethodChangeLogDto>>>;
