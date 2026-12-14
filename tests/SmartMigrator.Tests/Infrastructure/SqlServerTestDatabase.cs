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
    private const string LocalDb = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True";

    private static readonly Lazy<Task<string?>> Unavailable = new(ProbeAsync);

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
        return new SqlServerTestDatabase(ServerConnectionStringFromEnv, $"SmartMigratorTest_{Guid.NewGuid():N}");
    }

    public async Task<bool> ExistsAsync()
    {
        await using var conn = new SqlConnection(ServerConnectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM sys.databases WHERE name = @n", conn);
        cmd.Parameters.AddWithValue("@n", Name);
        return (int)(await cmd.ExecuteScalarAsync())! > 0;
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

    private static async Task<string?> ProbeAsync()
    {
        try
        {
            var cs = new SqlConnectionStringBuilder(ServerConnectionStringFromEnv) { ConnectTimeout = 5 }.ConnectionString;
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }
}
