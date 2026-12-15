using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Settings;

namespace Tawasol.Application.Features.Admin.Queries.GetAppSettings;

// إعدادات التشغيل للمراجعة من لوحة الحكيم، كلها أو مجموعة واحدة.
public record GetAppSettingsQuery(string? Group) : IRequest<Result<List<AppSettingDto>>>;
