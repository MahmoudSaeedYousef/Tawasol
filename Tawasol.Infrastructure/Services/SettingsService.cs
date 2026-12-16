using Microsoft.EntityFrameworkCore;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Application.Common.Settings;
using Tawasol.Domain.Entities;
using Tawasol.Infrastructure.Persistence;

namespace Tawasol.Infrastructure.Services;

public class SettingsService : ISettingsService
{
    private readonly AppDbContext _context;

    public SettingsService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<AppSetting>> GetByKeysAsync(
        string[] keys, CancellationToken ct = default)
    {
        return await _context.AppSettings.AsNoTracking()
            .Where(s => keys.Contains(s.Key))
            .OrderBy(s => s.Group).ThenBy(s => s.Key)
            .ToListAsync(ct);
    }

    public async Task<AppSetting?> UpdateExistingAsync(
        string key, string value, string? displayValue, Guid actorId, CancellationToken ct = default)
    {
        var displayKey = AppSettingKeys.SupportWhatsAppDisplay;
        var rows = await _context.AppSettings
            .Where(s => s.Key == key || (displayValue != null && s.Key == displayKey))
            .ToListAsync(ct);
        var setting = rows.SingleOrDefault(s => s.Key == key);
        var display = rows.SingleOrDefault(s => s.Key == displayKey);
        if (setting is null || (displayValue != null && display is null)) return null;

        setting.Update(value, actorId);
        if (displayValue != null) display!.Update(displayValue, actorId);
        await _context.SaveChangesAsync(ct);
        return setting;
    }

    public async Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken ct = default)
    {
        var setting = await _context.AppSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == key, ct);

        if (setting == null) return fallback;

        return bool.TryParse(setting.Value, out var parsed) ? parsed : fallback;
    }

    public async Task SetAsync(string key, bool value, Guid? updatedBy, CancellationToken ct = default, string? description = null)
    {
        var text = value ? "true" : "false";
        var setting = await _context.AppSettings.FirstOrDefaultAsync(s => s.Key == key, ct);

        if (setting == null)
        {
            await _context.AppSettings.AddAsync(
                new AppSetting(key, text, updatedBy, AppSettingTypes.Bool, AppSettingGroups.Operations, description), ct);
        }
        else
        {
            setting.Update(text, updatedBy);
        }

        await _context.SaveChangesAsync(ct);
    }
}
