using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartMigrator.Abstractions;

namespace SmartMigrator.SqlServer;

/// <summary>
/// <c>BACKUP DATABASE ... TO DISK ... WITH INIT</c> ile SQL Server yedeği alır.
/// Yedek klasörü, veritabanı SUNUCUSUNUN dosya sisteminde bulunur ve SQL Server hizmet hesabının
/// o klasöre yazma izni olmalıdır.
/// </summary>
public sealed partial class SqlServerBackupProvider(
    IOptions<SqlServerBackupOptions> options,
    ILogger<SqlServerBackupProvider> logger) : IDatabaseBackupProvider
{
    private readonly SqlServerBackupOptions _options = options.Value;

    /// <inheritdoc />
    public bool CanBackup(DbContext context) => context.Database.IsSqlServer();

    /// <inheritdoc />
    public async Task<string> BackupAsync(DbContext context, string folder, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        var db = context.Database;
        var connection = (SqlConnection)db.GetDbConnection();
        var openedHere = connection.State != System.Data.ConnectionState.Open;
        if (openedHere)
            await connection.OpenAsync(ct);

        try
        {
            var databaseName = connection.Database;
            var path = CombineServerPath(folder, BuildFileName(databaseName));
            var timeout = db.GetCommandTimeout() ?? 0; // 0 = sınırsız; büyük veritabanlarında yedek uzun sürebilir

            if (_options.CreateFolderIfMissing)
                await TryCreateFolderAsync(connection, folder, timeout, ct);

            var with = new List<string> { "INIT", "CHECKSUM", "NAME = @name" };
            if (_options.CopyOnly) with.Add("COPY_ONLY");
            if (_options.Compression) with.Add("COMPRESSION");

            // Veritabanı adı ve yol parametre olarak geçilir (SQL enjeksiyonuna kapalı).
            await using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = $"BACKUP DATABASE @db TO DISK = @path WITH {string.Join(", ", with)};";
                cmd.CommandTimeout = timeout;
                cmd.Parameters.AddWithValue("@db", databaseName);
                cmd.Parameters.AddWithValue("@path", path);
                cmd.Parameters.AddWithValue("@name", $"SmartMigrator migration öncesi yedek ({databaseName})");
                await cmd.ExecuteNonQueryAsync(ct);
            }

            if (_options.Verify)
            {
                await using var verify = connection.CreateCommand();
                verify.CommandText = "RESTORE VERIFYONLY FROM DISK = @path WITH CHECKSUM;";
                verify.CommandTimeout = timeout;
                verify.Parameters.AddWithValue("@path", path);
                await verify.ExecuteNonQueryAsync(ct);
                LogVerified(logger, path);
            }

            return path;
        }
        finally
        {
            if (openedHere)
                await connection.CloseAsync();
        }
    }

    /// <summary>
    /// SSMS'te elle çalıştırılacak geri yükleme komutu üretir:
    /// <code>
    /// USE [master];
    /// ALTER DATABASE [Db] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    /// RESTORE DATABASE [Db] FROM DISK = N'...bak' WITH REPLACE;
    /// ALTER DATABASE [Db] SET MULTI_USER;
    /// </code>
    /// Veritabanı adı QUOTENAME mantığıyla (<c>]</c> → <c>]]</c>), yol N'...' sabiti olarak (<c>'</c> → <c>''</c>) kaçışlanır.
    /// </summary>
    public string BuildRestoreCommand(string databaseName, string backupPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(databaseName);
        ArgumentException.ThrowIfNullOrEmpty(backupPath);
        var db = SqlIdentifier.Quote(databaseName);
        return string.Join(Environment.NewLine,
            "USE [master];",
            $"ALTER DATABASE {db} SET SINGLE_USER WITH ROLLBACK IMMEDIATE;",
            $"RESTORE DATABASE {db} FROM DISK = {SqlIdentifier.Literal(backupPath)} WITH REPLACE;",
            $"ALTER DATABASE {db} SET MULTI_USER;");
    }

    private string BuildFileName(string databaseName)
    {
        var safeName = string.Concat(databaseName.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '\\' or '/' or ':' ? '_' : c));
        return _options.FileNameFormat
            .Replace("{database}", safeName, StringComparison.OrdinalIgnoreCase)
            .Replace("{timestamp}", DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", System.Globalization.CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Yolu SUNUCUNUN işletim sistemine göre birleştirir. Uygulama Linux'ta, SQL Server Windows'ta
    /// (veya tersi) olabileceği için Path.Combine kullanılmaz; klasördeki ayırıcıya bakılır.
    /// </summary>
    internal static string CombineServerPath(string folder, string fileName)
    {
        var separator = folder.Contains('\\') || (folder.Length >= 2 && folder[1] == ':') ? '\\' : '/';
        return folder.TrimEnd('\\', '/') + separator + fileName;
    }

    private async Task TryCreateFolderAsync(SqlConnection connection, string folder, int timeout, CancellationToken ct)
    {
        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "EXEC master.dbo.xp_create_subdir @folder;";
            cmd.CommandTimeout = timeout;
            cmd.Parameters.AddWithValue("@folder", folder);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (SqlException ex)
        {
            LogCreateFolderFailed(logger, folder, ex.Message);
        }
    }

    [LoggerMessage(1100, LogLevel.Debug, "Yedek klasörü sunucuda oluşturulamadı ({Folder}): {Reason}. Klasörün var olduğu varsayılıyor.")]
    private static partial void LogCreateFolderFailed(ILogger logger, string folder, string reason);

    [LoggerMessage(1101, LogLevel.Information, "Yedek doğrulandı (RESTORE VERIFYONLY): {Path}")]
    private static partial void LogVerified(ILogger logger, string path);
}
