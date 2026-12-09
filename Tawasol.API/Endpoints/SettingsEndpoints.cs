using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;

namespace Tawasol.API.Endpoints;

// حدود الرفع كما يراها العميل: أرقام بس، عشان الموبايل يضغط على نفس السقف اللي السيرفر بيرفض عنده
public record UploadLimitsDto(
    long ImageTargetBytes,
    long ImageMaxBytes,
    long DocumentMaxBytes,
    int MaxFilesPerRequest);

public static class SettingsEndpoints
{
    public static void MapSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/settings");

        // بلا auth: العميل محتاج الأرقام قبل أي رفع، ومفيش فيها أي بيانات مستخدم
        group.MapGet("/uploads", (IOptions<UploadsOptions> uploadsOptions) =>
        {
            var options = uploadsOptions.Value;
            return Results.Ok(Result<UploadLimitsDto>.Success(new UploadLimitsDto(
                options.ImageTargetBytes,
                options.ImageMaxBytes,
                options.DocumentMaxBytes,
                options.MaxFilesPerRequest)));
        })
        .AllowAnonymous()
        .WithName("GetUploadLimits");
    }
}
