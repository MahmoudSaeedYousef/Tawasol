using Microsoft.EntityFrameworkCore;
using Tawasol.Application.Interfaces.Services;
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

    public async Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken ct = default)
    {
        var setting = await _context.AppSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == key, ct);

        if (setting == null) return fallback;

        return bool.TryParse(setting.Value, out var parsed) ? parsed : fallback;
    }

    public async Task SetAsync(string key, bool value, Guid? updatedBy, CancellationToken ct = default)
    {
        var text = value ? "true" : "false";
        var setting = await _context.AppSettings.FirstOrDefaultAsync(s => s.Key == key, ct);

        if (setting == null)
        {
            await _context.AppSettings.AddAsync(new AppSetting(key, text, updatedBy), ct);
        }
        else
        {
            setting.Update(text, updatedBy);
        }

        await _context.SaveChangesAsync(ct);
    }
}
