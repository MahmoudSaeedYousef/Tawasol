using Tawasol.Domain.Entities;

namespace Tawasol.Application.Interfaces.Services;

public interface ISettingsService
{
    Task<IReadOnlyList<AppSetting>> GetByKeysAsync(string[] keys, CancellationToken ct = default);

    Task<AppSetting?> UpdateExistingAsync(
        string key, string value, string? displayValue, Guid actorId, CancellationToken ct = default);

    Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken ct = default);
    Task SetAsync(string key, bool value, Guid? updatedBy, CancellationToken ct = default, string? description = null);
}
