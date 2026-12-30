using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Tawasol.Infrastructure.Persistence;

/// <summary>
/// جمل SQL ما بتظهرش في اللوج إلا لو الاستعلام بطيء أو فشل.
/// لوج EF Core الافتراضي (كل استعلام بنصه الكامل) مخفي من إعدادات
/// Serilog، والـinterceptor ده هو الاستثناء الوحيد: بطيء أو فاشل بس،
/// وبنص الاستعلام من غير قيم الباراميترز — القيم فيها أسماء وأرقام
/// ومبالغ ما ينفعش تتسرب للوج الحاوية.
/// </summary>
public sealed class SlowQueryLoggingInterceptor(
    ILogger<SlowQueryLoggingInterceptor> logger) : DbCommandInterceptor
{
    private static readonly TimeSpan SlowThreshold = TimeSpan.FromMilliseconds(500);
    private const int MaxCommandTextLength = 500;

    public override DbDataReader ReaderExecuted(
        DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    {
        LogIfSlow(command, eventData.Duration);
        return result;
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
        CancellationToken cancellationToken = default)
    {
        LogIfSlow(command, eventData.Duration);
        return ValueTask.FromResult(result);
    }

    public override int NonQueryExecuted(
        DbCommand command, CommandExecutedEventData eventData, int result)
    {
        LogIfSlow(command, eventData.Duration);
        return result;
    }

    public override ValueTask<int> NonQueryExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, int result,
        CancellationToken cancellationToken = default)
    {
        LogIfSlow(command, eventData.Duration);
        return ValueTask.FromResult(result);
    }

    public override object? ScalarExecuted(
        DbCommand command, CommandExecutedEventData eventData, object? result)
    {
        LogIfSlow(command, eventData.Duration);
        return result;
    }

    public override ValueTask<object?> ScalarExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, object? result,
        CancellationToken cancellationToken = default)
    {
        LogIfSlow(command, eventData.Duration);
        return ValueTask.FromResult(result);
    }

    public override void CommandFailed(DbCommand command, CommandErrorEventData eventData) =>
        LogFailure(command, eventData);

    public override Task CommandFailedAsync(
        DbCommand command, CommandErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        LogFailure(command, eventData);
        return Task.CompletedTask;
    }

    private void LogIfSlow(DbCommand command, TimeSpan duration)
    {
        if (duration < SlowThreshold)
            return;

        logger.LogWarning(
            "استعلام بطيء {DurationMs:F0}ms: {CommandText}",
            duration.TotalMilliseconds, Truncate(command.CommandText));
    }

    private void LogFailure(DbCommand command, CommandErrorEventData eventData)
    {
        logger.LogError(
            "استعلام فشل بعد {DurationMs:F0}ms: {Error} | {CommandText}",
            eventData.Duration.TotalMilliseconds,
            eventData.Exception.Message,
            Truncate(command.CommandText));
    }

    private static string Truncate(string commandText)
    {
        var singleLine = commandText.ReplaceLineEndings(" ").Trim();
        return singleLine.Length <= MaxCommandTextLength
            ? singleLine
            : singleLine[..MaxCommandTextLength] + "…";
    }
}
