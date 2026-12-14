using Microsoft.Data.SqlClient;

namespace SmartMigrator.Tests.Infrastructure;

/// <summary>
/// Her test için benzersiz adlı geçici bir veritabanı adı üretir ve test sonunda siler.
/// Sunucu bağlantısı <c>SMARTMIGRATOR_TEST_SQLSERVER</c> ortam değişkeninden okunur;
/// tanımlı değilse LocalDB (<c>(localdb)\MSSQLLocalDB</c>) kullanılır.
/// Sunucuya ulaşılamazsa test "atlandı" olarak işaretlenir.
/// </summary>
public sealed class SqlServerTestDatabase : IAsyncDisposable
{
    public const string EnvVar = "SMARTMIGRATOR_TEST_SQLSERVER";
    public const string BackupFolderEnvVar = "SMARTMIGRATOR_TEST_BACKUPFOLDER";

    /// <summary>
    /// Test yedeklerinin yazılacağı klasör (SUNUCU tarafında). Varsayılan: geçici klasör
    /// (LocalDB aynı makinede çalıştığı için uygundur). Uzak/Docker sunucuda ortam değişkeniyle verin.
    /// </summary>
    public static string BackupFolder =>
        Environment.GetEnvironmentVariable(BackupFolderEnvVar) is { Length: > 0 } f
            ? f
            : Path.Combine(Path.GetTempPath(), "SmartMigratorTests");
    private const string LocalDb = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True";

    private static readonly Lazy<Task<string?>> Unavailable = new(ProbeAsync);

    public const string NamePrefix = "SmartMigratorTest_";

    private SqlServerTestDatabase(string serverConnectionString, string name)
    {
        ServerConnectionString = serverConnectionString;
        Name = name;
        ConnectionString = new SqlConnectionStringBuilder(serverConnectionString) { InitialCatalog = name }.ConnectionString;
    }

    public static string ServerConnectionStringFromEnv =>
        Environment.GetEnvironmentVariable(EnvVar) is { Length: > 0 } cs ? cs : LocalDb;

    public string ServerConnectionString { get; }
    public string Name { get; }
    public string ConnectionString { get; }

    /// <summary>Yeni geçici veritabanı tanımı oluşturur (veritabanının kendisi migration ile oluşur).</summary>
    public static async Task<SqlServerTestDatabase> CreateAsync()
    {
        var reason = await Unavailable.Value;
        Assert.SkipWhen(reason is not null, $"SQL Server'a ulaşılamadı; entegrasyon testi atlandı. {reason}");
        return new SqlServerTestDatabase(ServerConnectionStringFromEnv, $"{NamePrefix}{Guid.NewGuid():N}");
    }

    public async Task<bool> ExistsAsync()
    {
        await using var conn = new SqlConnection(ServerConnectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM sys.databases WHERE name = @n", conn);
        cmd.Parameters.AddWithValue("@n", Name);
        return (int)(await cmd.ExecuteScalarAsync())! > 0;
    }

    /// <summary>SQL komutu çalıştırıp tek değer döner (sunucu bağlantısında, master üzerinde).</summary>
    public async Task<object?> ScalarAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new SqlConnection(ServerConnectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        foreach (var (n, v) in parameters) cmd.Parameters.AddWithValue(n, v);
        return await cmd.ExecuteScalarAsync();
    }

    /// <summary>
    /// Yarıda kesilen önceki test koşularından kalan (2 saatten eski) geçici veritabanlarını temizler.
    /// </summary>
    private static async Task DropStaleDatabasesAsync(SqlConnection conn)
    {
        var stale = new List<string>();
        await using (var cmd = new SqlCommand(
            "SELECT name FROM sys.databases WHERE name LIKE @prefix AND create_date < DATEADD(HOUR, -2, GETDATE())", conn))
        {
            cmd.Parameters.AddWithValue("@prefix", NamePrefix.Replace("_", "[_]") + "%");
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync()) stale.Add(reader.GetString(0));
        }

        foreach (var name in stale)
        {
            try
            {
                await using var drop = new SqlCommand(
                    $"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}];", conn);
                await drop.ExecuteNonQueryAsync();
            }
            catch (SqlException) { /* başka bir koşu kullanıyor olabilir; sorun değil */ }
        }
    }

    public async ValueTask DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        await using var conn = new SqlConnection(ServerConnectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(
            $"""
            IF DB_ID(N'{Name}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{Name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{Name}];
            END
            """, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Yedekten yeni bir geçici veritabanına geri yükler (dosyalar sunucunun varsayılan veri klasörüne taşınır).
    /// Dönen nesne dispose edildiğinde geri yüklenen veritabanı da silinir.
    /// </summary>
    public async Task<SqlServerTestDatabase> RestoreCopyAsync(string backupPath)
    {
        var copy = new SqlServerTestDatabase(ServerConnectionString, $"{NamePrefix}{Guid.NewGuid():N}");
        await using var conn = new SqlConnection(ServerConnectionString);
        await conn.OpenAsync();

        string dataPath;
        await using (var cmd = new SqlCommand("SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(4000))", conn))
            dataPath = (string)(await cmd.ExecuteScalarAsync())!;

        var moves = new List<(string Logical, string Physical)>();
        await using (var cmd = new SqlCommand("RESTORE FILELISTONLY FROM DISK = @p", conn))
        {
            cmd.Parameters.AddWithValue("@p", backupPath);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var logical = reader.GetString(reader.GetOrdinal("LogicalName"));
                var ext = reader.GetString(reader.GetOrdinal("Type")) == "L" ? "_log.ldf" : ".mdf";
                moves.Add((logical, dataPath + copy.Name + "_" + moves.Count + ext));
            }
        }

        await using (var cmd = new SqlCommand { Connection = conn })
        {
            var parts = new List<string>();
            for (var i = 0; i < moves.Count; i++)
            {
                parts.Add($"MOVE @l{i} TO @f{i}");
                cmd.Parameters.AddWithValue($"@l{i}", moves[i].Logical);
                cmd.Parameters.AddWithValue($"@f{i}", moves[i].Physical);
            }
            cmd.CommandText = $"RESTORE DATABASE [{copy.Name}] FROM DISK = @p WITH {string.Join(", ", parts)}";
            cmd.Parameters.AddWithValue("@p", backupPath);
            await cmd.ExecuteNonQueryAsync();
        }
        return copy;
    }

    private static async Task<string?> ProbeAsync()
    {
        try
        {
            // LocalDB ilk açılışta (soğuk başlatma) 10-20 sn sürebilir; kısa zaman aşımı testleri gereksiz yere atlatır.
            var cs = new SqlConnectionStringBuilder(ServerConnectionStringFromEnv) { ConnectTimeout = 60 }.ConnectionString;
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await DropStaleDatabasesAsync(conn);
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }
}
