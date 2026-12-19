using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.AppReleases;

namespace Tawasol.Application.Features.Admin.Queries.GetAppReleaseChangeLogs;

// سجل تدقيق بيان الإصدار للحكيم: الأحدث الأول، بعدد محدود.
public record GetAppReleaseChangeLogsQuery(
    string Channel, string Platform, int Take = 100)
    : IRequest<Result<List<AppReleaseManifestChangeLogDto>>>;
