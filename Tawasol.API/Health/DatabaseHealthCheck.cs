using Microsoft.Extensions.Diagnostics.HealthChecks;
using Tawasol.Infrastructure.Persistence;

namespace Tawasol.API.Health;

/// <summary>
/// فحص صحة قاعدة البيانات الحقيقية  عبر AppDbContext،
/// يعمل مع أي مزود تضبطه في AppDbContext (SQL Server أو Postgres).
/// </summary>
public class DatabaseHealthCheck(IServiceScopeFactory scopeFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var canConnect = await dbContext.Database.CanConnectAsync(cancellationToken);

            return canConnect
                ? HealthCheckResult.Healthy("Database reachable.")
                : HealthCheckResult.Unhealthy("Cannot open a connection to the database.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Database health check failed.", ex);
        }
    }
}
