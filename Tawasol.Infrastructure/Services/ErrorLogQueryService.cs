using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.Admin;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Infrastructure.Persistence;

namespace Tawasol.Infrastructure.Services;

// قراءة جدول اللوج اللي Serilog بيكتب فيه. الجدول مش mapped في AppDbContext
// (مش كيان بيزنس)، فبنقرأه بـSQL مباشر على نفس الاتصال.
// قراءة بس، ومفيش أي تعديل على السجل من هنا.
public class ErrorLogQueryService(AppDbContext context, IOptions<ErrorLogOptions> options)
    : IErrorLogQueryService
{
    private const string Columns =
        "Id, TimeStamp, Level, TraceId, Path, Method, StatusCode, DurationMs, UserId, UserRole, Category";

    private readonly string _table = SafeTableName(options.Value.TableName);

    public async Task<PagedResult<ErrorLogDto>> GetAsync(
        int pageNumber,
        int pageSize,
        string? category,
        string? search,
        CancellationToken ct = default)
    {
        if (pageNumber < 1) pageNumber = 1;
        if (pageSize is < 1 or > 100) pageSize = 25;

        DbConnection connection = context.Database.GetDbConnection();
        bool openedHere = connection.State != ConnectionState.Open;
        if (openedHere) await connection.OpenAsync(ct);

        try
        {
            int total = await CountAsync(connection, category, search, ct);
            List<ErrorLogDto> items = await ReadAsync(connection, pageNumber, pageSize, category, search, ct);
            return PagedResult<ErrorLogDto>.Success(items, total, pageNumber, pageSize);
        }
        finally
        {
            if (openedHere) await connection.CloseAsync();
        }
    }

    private async Task<int> CountAsync(
        DbConnection connection, string? category, string? search, CancellationToken ct)
    {
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(1) FROM [{_table}]" + Where(category, search, command);

        object? value = await command.ExecuteScalarAsync(ct);
        return value is null or DBNull ? 0 : Convert.ToInt32(value);
    }

    private async Task<List<ErrorLogDto>> ReadAsync(
        DbConnection connection, int pageNumber, int pageSize, string? category, string? search, CancellationToken ct)
    {
        await using DbCommand command = connection.CreateCommand();
        command.CommandText =
            $"SELECT {Columns} FROM [{_table}]" +
            Where(category, search, command) +
            " ORDER BY Id DESC OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY";

        AddParameter(command, "@skip", (pageNumber - 1) * pageSize);
        AddParameter(command, "@take", pageSize);

        List<ErrorLogDto> items = new();
        await using DbDataReader reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(new ErrorLogDto(
                Id: reader.GetInt32(0),
                TimeStamp: reader.GetDateTime(1),
                Level: Text(reader, 2),
                TraceId: Text(reader, 3),
                Path: Text(reader, 4),
                Method: Text(reader, 5),
                StatusCode: Number(reader, 6),
                DurationMs: Number(reader, 7),
                UserId: Text(reader, 8),
                UserRole: Text(reader, 9),
                Category: Text(reader, 10)));
        }

        return items;
    }

    private static string Where(string? category, string? search, DbCommand command)
    {
        string where = string.Empty;

        if (!string.IsNullOrWhiteSpace(category))
        {
            where += " AND Category = @category";
            AddParameter(command, "@category", category.Trim());
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            where += " AND Path LIKE @search";
            AddParameter(command, "@search", $"%{search.Trim()}%");
        }

        return where.Length == 0 ? string.Empty : " WHERE 1=1" + where;
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static string? Text(DbDataReader reader, int index)
        => reader.IsDBNull(index) ? null : reader.GetString(index);

    private static int? Number(DbDataReader reader, int index)
        => reader.IsDBNull(index) ? null : Convert.ToInt32(reader.GetValue(index));

    // اسم الجدول بييجي من الإعدادات، فبنقبل حروف وأرقام وأندر سكور بس.
    private static string SafeTableName(string? configured)
    {
        string name = string.IsNullOrWhiteSpace(configured) ? "Logs" : configured.Trim();

        foreach (char c in name)
        {
            if (!char.IsLetterOrDigit(c) && c != '_')
                return "Logs";
        }

        return name;
    }
}
