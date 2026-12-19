using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.AppReleases;

namespace Tawasol.Application.Features.AppReleases.Queries.GetAppReleaseManifest;

// البيان العام اللي التطبيق بيفحصه. ClientVersionCode من هيدر
// X-App-Version-Code وبيتعدّ مجمّعًا باليوم من غير أي معرّف.
public record GetAppReleaseManifestQuery(
    string Channel,
    string Platform,
    int? ClientVersionCode = null) : IRequest<Result<AppReleaseManifestDto>>;
