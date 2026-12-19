using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.AppReleases;

namespace Tawasol.Application.Features.Admin.Queries.GetAppClientVersionStats;

// انتشار نسخ التطبيق اللي فحصت البيان في آخر أيام، مجمّعًا برقم
// الإصدار بس. ده الرقم اللي أي قرار حد أدنى أو إجبار يتبني عليه.
public record GetAppClientVersionStatsQuery(
    string Channel, string Platform, int Days = 30)
    : IRequest<Result<List<AppClientVersionStatDto>>>;
