using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.AppReleases;

namespace Tawasol.Application.Features.Admin.Queries.GetAdminAppReleaseManifest;

// بيان الإصدار كما تراه الإدارة، بما فيه المسودة بلا توقيع وحمولتها
// القانونية الجاهزة للتوقيع بره السيرفر.
public record GetAdminAppReleaseManifestQuery(string Channel, string Platform)
    : IRequest<Result<AppReleaseManifestDto>>;
