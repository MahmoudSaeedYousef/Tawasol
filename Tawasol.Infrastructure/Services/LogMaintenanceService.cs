using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Infrastructure.Persistence;

namespace Tawasol.Infrastructure.Services;

/// <summary>
/// مسح جدول اللوج على دفعات صغيرة عشان مفيش قفل طويل على الجدول.
/// كل دفعة استعلام واحد، وبين الدفعات وقفة قصيرة.
/// </summary>
public class LogMaintenanceService(
    AppDbContext dbContext,
    IOptions<ErrorLogOptions> options,
    ILogger<LogMaintenanceService> logger) : ILogMaintenanceService
{
    private const int BatchPauseMs = 200;

    private readonly ErrorLogOptions _options = options.Value;

    public async Task<int> DeleteOlderThanAsync(CancellationToken cancellationToken)
    {
        var table = TableName();
        var batchSize = BatchSize();
        var cutoff = DateTime.UtcNow.AddDays(-RetentionDays());

        var sql = $"DELETE TOP ({{0}}) FROM [{table}] WHERE [TimeStamp] < {{1}}";

        var total = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            var deleted = await dbContext.Database.ExecuteSqlRawAsync(
                sql, new object?[] { batchSize, cutoff }, cancellationToken);

            total += deleted;
            if (deleted < batchSize) break;

            await Task.Delay(BatchPauseMs, cancellationToken);
        }

        return total;
    }

    public async Task<int> TrimToMaxRowsAsync(CancellationToken cancellationToken)
    {
        var table = TableName();
        var batchSize = BatchSize();
        var maxRows = MaxRows();

        // بيحذف الأقدم من الصف رقم maxRows، ولو الصفوف أقل من الحد مفيش حاجة بتتحذف
        var sql =
            $"DELETE TOP ({{0}}) FROM [{table}] WHERE [Id] < (" +
            $"SELECT MIN([Id]) FROM (SELECT TOP ({{1}}) [Id] FROM [{table}] ORDER BY [Id] DESC) AS newest)";

        var total = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            var deleted = await dbContext.Database.ExecuteSqlRawAsync(
                sql, new object?[] { batchSize, maxRows }, cancellationToken);

            total += deleted;
            if (deleted < batchSize) break;

            await Task.Delay(BatchPauseMs, cancellationToken);
        }

        return total;
    }

    // اسم الجدول بيتحط في الاستعلام، فبنقبله لو حروف وأرقام وشرطة سفلية بس
    private string TableName()
    {
        var name = _options.TableName;
        if (!string.IsNullOrWhiteSpace(name) && Regex.IsMatch(name, "^[A-Za-z_][A-Za-z0-9_]*$"))
            return name;

        logger.LogWarning("اسم جدول اللوج غير صالح في الإعداد، سيتم استخدام Logs");
        return "Logs";
    }

    private int RetentionDays() => Math.Max(1, _options.RetentionDays);
    private int MaxRows() => Math.Max(1, _options.MaxRows);
    private int BatchSize() => Math.Clamp(_options.BatchSize, 1, 100_000);
}
