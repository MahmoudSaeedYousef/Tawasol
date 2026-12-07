namespace Tawasol.Application.Interfaces.Services;

public interface ISettingsService
{
    Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken ct = default);
    Task SetAsync(string key, bool value, Guid? updatedBy, CancellationToken ct = default);
}
