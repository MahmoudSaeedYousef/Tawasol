using MediatR;
using Tawasol.Application.Common.AppReleases;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.AppReleases;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.AppReleases.Queries.GetAppReleaseManifest;

public class GetAppReleaseManifestQueryHandler(IAppReleaseRepository repository)
    : IRequestHandler<GetAppReleaseManifestQuery, Result<AppReleaseManifestDto>>
{
    public const string NotPublishedCode = "APP_RELEASE_MANIFEST_NOT_PUBLISHED";

    public async Task<Result<AppReleaseManifestDto>> Handle(
        GetAppReleaseManifestQuery request, CancellationToken ct)
    {
        var channel = request.Channel?.Trim() ?? string.Empty;
        var platform = request.Platform?.Trim() ?? string.Empty;
        if (!AppReleaseChannels.IsKnown(channel)
            || !AppReleasePlatforms.IsKnown(platform))
        {
            return Result<AppReleaseManifestDto>.Failure(
                "قناة أو منصة البيان مش معروفة.", "مش موجود",
                code: NotPublishedCode);
        }

        // عدّ نسخة العميل قبل الرد حتى لو مفيش بيان منشور: معرفة
        // مين على نسخة قديمة هي أساس أي قرار حد أدنى بعد كده.
        // رقم بره حدود معقولة بيتهمل ولا يوقف الفحص.
        if (request.ClientVersionCode is >= 1 and <= 100000)
        {
            var now = DateTime.UtcNow;
            await repository.RecordClientVersionCheckAsync(
                channel, platform, request.ClientVersionCode.Value,
                now.Date, now, ct);
        }

        var manifest = await repository.GetAsync(channel, platform, ct);
        // المسودة بلا توقيع لا تُنشر: التطبيق لا يثق إلا في بيان
        // موقّع بمفتاح خارج السيرفر.
        if (manifest is null || !manifest.IsSigned)
        {
            return Result<AppReleaseManifestDto>.Failure(
                "لسه مفيش بيان إصدار منشور.", "مش موجود",
                code: NotPublishedCode);
        }

        return Result<AppReleaseManifestDto>.Success(
            AppReleaseManifestMapping.ToDto(manifest), "تم جلب بيان الإصدار");
    }
}
