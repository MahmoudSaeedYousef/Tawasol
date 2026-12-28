using System.Text.RegularExpressions;
using MediatR;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.Settings;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Admin.Commands.UpdateAppSetting;

public class UpdateAppSettingCommandHandler(
    ISettingsService settingsService,
    ICaseUpdateService caseUpdateService,
    ILogger<UpdateAppSettingCommandHandler> logger)
    : IRequestHandler<UpdateAppSettingCommand, Result<AppSettingDto>>
{
    public async Task<Result<AppSettingDto>> Handle(UpdateAppSettingCommand request, CancellationToken ct)
    {
        var value = request.Value?.Trim() ?? string.Empty;
        string? display = null;
        switch (request.Key)
        {
            case AppSettingKeys.SupportWhatsAppNumber:
                display = request.DisplayValue?.Trim();
                if (!Regex.IsMatch(value, @"\A[1-9][0-9]{7,14}\z") || !MatchesDisplay(value, display))
                    return Result<AppSettingDto>.Failure("اكتب رقم واتساب بالصيغة الدولية من غير +، ورقم عرض مطابق له.");
                break;
            case AppSettingKeys.VillageName:
            case AppSettingKeys.CommitteeName:
                if (value.Length is < 1 or > 160 || value.Any(char.IsControl) || request.DisplayValue != null)
                    return Result<AppSettingDto>.Failure("اكتب اسم من حرف واحد لـ160 حرف على سطر واحد.");
                break;
            case AppSettingKeys.FeedbackEnabled:
                // مفتاح قفل/فتح استقبال الشكاوى والاقتراحات عند
                // الحكيم: true/false بس، وبيتخزن بصيغته الموحدة
                if (!bool.TryParse(value, out var feedbackEnabled) || request.DisplayValue != null)
                    return Result<AppSettingDto>.Failure("قيمة مفتاح استقبال الشكاوى والاقتراحات لازم تكون true أو false.");
                value = feedbackEnabled ? "true" : "false";
                break;
            default:
                return Result<AppSettingDto>.Failure("المفتاح مش متاح للتعديل من هنا.");
        }

        var setting = await settingsService.UpdateExistingAsync(request.Key, value, display, request.ActorId, ct);
        if (setting is null)
            return Result<AppSettingDto>.Failure("صف الإعداد مش موجود. اتأكد إن الميجريشن اتنفّذت.");

        logger.LogInformation("Public app setting changed. Key: {Key}, ChangedByUserId: {UserId}, ChangedAtUtc: {ChangedAtUtc}",
            setting.Key, request.ActorId, setting.UpdatedAt);

        await caseUpdateService.NotifyAppSettingChangedAsync(setting.Key);

        return Result<AppSettingDto>.Success(new AppSettingDto(setting.Key, setting.Value,
            setting.Type, setting.Group, setting.Description, setting.UpdatedAt, setting.UpdatedBy));
    }

    // رقم العرض واللينك لازم يوصلوا لنفس الرقم. نقبل العرض الدولي أو المحلي في مصر.
    private static bool MatchesDisplay(string number, string? display)
    {
        if (display is null || !Regex.IsMatch(display, @"\A\+?[0-9][0-9 -]{6,28}[0-9]\z")) return false;
        var compact = display.Replace(" ", "").Replace("-", "");
        if (compact.StartsWith('+')) return compact[1..] == number;
        return compact == number || (number.StartsWith("20") && compact == "0" + number[2..]);
    }
}
