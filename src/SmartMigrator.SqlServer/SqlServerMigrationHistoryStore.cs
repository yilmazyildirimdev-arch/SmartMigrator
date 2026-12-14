using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SmartMigrator.Abstractions;
using SmartMigrator.Models;

namespace SmartMigrator.SqlServer;

/// <summary>
/// Genişletilmiş migration geçmişini SQL Server'da (varsayılan <c>[__SmartMigratorHistory]</c>) saklar.
/// Tablo kullanıcının EF modeline eklenmez; ilk yazmada ham SQL ile oluşturulur.
/// </summary>
public sealed class SqlServerMigrationHistoryStore : IMigrationHistoryStore
{
    private const int ObjectAlreadyExists = 2714;

    /// <inheritdoc />
    public bool CanStore(DbContext context) => context.Database.IsSqlServer();

    /// <inheritdoc />
    public Task EnsureCreatedAsync(DbContext context, string tableName, CancellationToken ct = default) =>
        SqlServerConnectionScope.RunAsync(context, async (conn, tx) =>
        {
            await EnsureCreatedCoreAsync(conn, tx, tableName, ct);
            return true;
        }, ct);

    /// <inheritdoc />
    public Task AddAsync(DbContext context, string tableName, MigrationHistoryEntry entry, CancellationToken ct = default) =>
        SqlServerConnectionScope.RunAsync(context, async (conn, tx) =>
        {
            await EnsureCreatedCoreAsync(conn, tx, tableName, ct);

            await using var cmd = new SqlCommand(
                $"""
                INSERT INTO {SqlIdentifier.QuoteMultipart(tableName)}
                    ([MigrationIds], [AppliedAtUtc], [AppliedBy], [MachineName], [EnvironmentName],
                     [DurationMs], [BackupPath], [Success], [Error], [LibraryVersion], [RestoreCommand])
                VALUES (@ids, @at, @by, @machine, @env, @ms, @backup, @success, @error, @version, @restore);
                """, conn, tx);
            cmd.Parameters.AddWithValue("@ids", string.Join(",", entry.MigrationIds));
            cmd.Parameters.Add(new SqlParameter("@at", System.Data.SqlDbType.DateTime2) { Value = entry.AppliedAtUtc });
            cmd.Parameters.AddWithValue("@by", Truncate(entry.AppliedBy, 256));
            cmd.Parameters.AddWithValue("@machine", Truncate(entry.MachineName, 256));
            cmd.Parameters.AddWithValue("@env", Truncate(entry.EnvironmentName, 64));
            cmd.Parameters.AddWithValue("@ms", entry.DurationMs);
            cmd.Parameters.AddWithValue("@backup", (object?)Truncate(entry.BackupPath, 1024) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@success", entry.Success);
            cmd.Parameters.AddWithValue("@error", (object?)entry.Error ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@version", Truncate(entry.LibraryVersion, 32));
            cmd.Parameters.AddWithValue("@restore", (object?)entry.RestoreCommand ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct);
            return true;
        }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<MigrationHistoryEntry>> GetRecentAsync(DbContext context, string tableName, int count, CancellationToken ct = default) =>
        SqlServerConnectionScope.RunAsync<IReadOnlyList<MigrationHistoryEntry>>(context, async (conn, tx) =>
        {
            var table = SqlIdentifier.QuoteMultipart(tableName);

            // Okuma tabloyu yükseltmez; eski şemada (RestoreCommand kolonu yoksa) NULL döndürülür.
            bool hasRestoreColumn;
            await using (var check = new SqlCommand("SELECT COL_LENGTH(@name, 'RestoreCommand')", conn, tx))
            {
                check.Parameters.AddWithValue("@name", table);
                hasRestoreColumn = await check.ExecuteScalarAsync(ct) is not (null or DBNull);
            }
            var restoreColumn = hasRestoreColumn ? "[RestoreCommand]" : "CAST(NULL AS nvarchar(max)) AS [RestoreCommand]";

            await using var cmd = new SqlCommand(
                $"""
                IF OBJECT_ID(@name, N'U') IS NOT NULL
                    SELECT TOP (@count) [Id], [MigrationIds], [AppliedAtUtc], [AppliedBy], [MachineName], [EnvironmentName],
                           [DurationMs], [BackupPath], [Success], [Error], [LibraryVersion], {restoreColumn}
                    FROM {table}
                    ORDER BY [Id] DESC;
                """, conn, tx);
            cmd.Parameters.AddWithValue("@name", table);
            cmd.Parameters.AddWithValue("@count", count);

            var result = new List<MigrationHistoryEntry>();
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var ids = r.GetString(1);
                result.Add(new MigrationHistoryEntry(
                    Id: r.GetInt32(0),
                    MigrationIds: ids.Length == 0 ? [] : ids.Split(','),
                    AppliedAtUtc: DateTime.SpecifyKind(r.GetDateTime(2), DateTimeKind.Utc),
                    AppliedBy: r.GetString(3),
                    MachineName: r.GetString(4),
                    EnvironmentName: r.GetString(5),
                    DurationMs: r.GetInt64(6),
                    BackupPath: r.IsDBNull(7) ? null : r.GetString(7),
                    Success: r.GetBoolean(8),
                    Error: r.IsDBNull(9) ? null : r.GetString(9),
                    LibraryVersion: r.GetString(10),
                    RestoreCommand: r.IsDBNull(11) ? null : r.GetString(11)));
            }
            return result;
        }, ct);

    private static async Task EnsureCreatedCoreAsync(SqlConnection conn, SqlTransaction? tx, string tableName, CancellationToken ct)
    {
        var table = SqlIdentifier.QuoteMultipart(tableName);
        var pk = SqlIdentifier.Quote("PK_" + SqlIdentifier.LastPart(tableName));
        await using var cmd = new SqlCommand(
            $"""
            IF OBJECT_ID(@name, N'U') IS NULL
            CREATE TABLE {table} (
                [Id]              int IDENTITY(1,1) NOT NULL CONSTRAINT {pk} PRIMARY KEY,
                [MigrationIds]    nvarchar(max)  NOT NULL,
                [AppliedAtUtc]    datetime2      NOT NULL,
                [AppliedBy]       nvarchar(256)  NOT NULL,
                [MachineName]     nvarchar(256)  NOT NULL,
                [EnvironmentName] nvarchar(64)   NOT NULL,
                [DurationMs]      bigint         NOT NULL,
                [BackupPath]      nvarchar(1024) NULL,
                [Success]         bit            NOT NULL,
                [Error]           nvarchar(max)  NULL,
                [LibraryVersion]  nvarchar(32)   NOT NULL,
                [RestoreCommand]  nvarchar(max)  NULL
            );

            -- Şema yükseltmesi: RestoreCommand kolonu olmadan oluşturulmuş eski tablolar
            IF COL_LENGTH(@name, 'RestoreCommand') IS NULL
                ALTER TABLE {table} ADD [RestoreCommand] nvarchar(max) NULL;
            """, conn, tx);
        cmd.Parameters.AddWithValue("@name", table);
        try
        {
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (SqlException ex) when (ex.Number == ObjectAlreadyExists)
        {
            // Aynı anda açılan başka bir uygulama örneği tabloyu az önce oluşturdu; sorun değil.
        }
    }

    private static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];
}
