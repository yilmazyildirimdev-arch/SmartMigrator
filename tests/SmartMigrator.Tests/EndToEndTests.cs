using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartMigrator.Abstractions;
using SmartMigrator.Models;
using SmartMigrator.Tests.Infrastructure;
using SmartMigrator.Tests.TestModel.Inventory;

namespace SmartMigrator.Tests;

/// <summary>
/// Faz 8: uçtan uca senaryo. Kütüphane bir uygulamaya README'deki gibi eklenir ve
/// boş veritabanı → migrate → (yeni sürüm) → yedek + migrate akışı doğrulanır.
/// </summary>
public class EndToEndTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public sealed class SeedHook : IMigrationHook<InventoryContext>
    {
        public static int AfterCalls;
        public Task OnBeforeMigrateAsync(InventoryContext c, IReadOnlyList<string> p, CancellationToken ct) => Task.CompletedTask;
        public async Task OnAfterMigrateAsync(InventoryContext c, MigrationReport r, CancellationToken ct)
        {
            Interlocked.Increment(ref AfterCalls);
            if (!await c.Products.AnyAsync(ct))
            {
                c.Products.Add(new Product { Name = "Seed ürünü", Barcode = "000" });
                await c.SaveChangesAsync(ct);
            }
        }
    }

    /// <summary>Uygulamayı README'deki kullanım şekliyle (appsettings + zincirleme çağrılar) kurar.</summary>
    private static async Task<WebApplication> StartAppAsync(string connectionString)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Staging" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["SmartMigrator:AutoMigrate"] = "true",
            ["SmartMigrator:BackupBeforeMigrate"] = "true",
            ["SmartMigrator:BackupFolder"] = SqlServerTestDatabase.BackupFolder,
            ["SmartMigrator:AllowedEnvironments:0"] = "Development",
            ["SmartMigrator:AllowedEnvironments:1"] = "Staging",
            ["SmartMigrator:FailOnError"] = "true",
            ["SmartMigrator:CommandTimeoutSeconds"] = "300",
        });

        builder.Services.AddDbContext<InventoryContext>(o => o.UseSqlServer(connectionString));
        builder.Services
            .AddSmartMigrator<InventoryContext>(builder.Configuration)
            .UseSqlServerBackup()
            .AddHook<SeedHook>();
        builder.Services.AddHealthChecks().AddPendingMigrationsCheck<InventoryContext>();

        var app = builder.Build();
        app.MapMigrationStatus("/api/sistem/migrations");
        app.MapHealthChecks("/health");
        await app.StartAsync(Ct);
        return app;
    }

    [Fact]
    public async Task Empty_database_to_latest_with_backup_report_and_endpoints()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var initial = "";

        // --- 1) Boş veritabanı: uygulama ilk kez açılıyor ---
        await using (var app = await StartAppAsync(db.ConnectionString))
        {
            Assert.Equal("Degraded", await app.GetTestClient().GetStringAsync("/health", Ct));

            var first = await app.RunMigrationsAsync<InventoryContext>(Ct);

            Assert.True(first.Success, first.Error);
            Assert.Null(first.BackupPath);                 // veritabanı yoktu → yedek alınacak bir şey yok
            Assert.Equal(2, first.AppliedThisRun.Count);
            Assert.Empty(first.Pending);
            Assert.Equal(5, first.DestructiveWarnings.Count); // ikinci migration yıkıcı
            Assert.True(await db.ExistsAsync());
            Assert.Equal("Healthy", await app.GetTestClient().GetStringAsync("/health", Ct));
            initial = first.Applied[0];
        }

        // --- 2) "Canlı" veritabanını bir önceki sürüme döndür ve gerçekçi veri koy ---
        await using (var scope = new ServiceCollection()
                         .AddDbContext<InventoryContext>(o => o.UseSqlServer(db.ConnectionString))
                         .BuildServiceProvider())
        using (var s = scope.CreateScope())
        {
            var ctx = s.ServiceProvider.GetRequiredService<InventoryContext>();
            await ctx.GetService<IMigrator>().MigrateAsync(initial, cancellationToken: Ct);
            await ctx.Database.ExecuteSqlRawAsync(
                "DELETE FROM Products; INSERT INTO Products (Name, Description, Sku) VALUES (N'Eski ürün', N'Silinecek açıklama', N'ESK-1');", Ct);
        }

        // --- 3) Yeni sürüm yayında: uygulama yeniden açılıyor → yedek + migrate ---
        SeedHook.AfterCalls = 0;
        await using (var app = await StartAppAsync(db.ConnectionString))
        {
            var report = await app.RunMigrationsAsync<InventoryContext>(Ct);

            Assert.True(report.Success, report.Error);
            Assert.Single(report.AppliedThisRun);
            Assert.EndsWith("_RemoveLegacyColumns", report.AppliedThisRun[0]);
            Assert.Equal(2, report.Applied.Count);
            Assert.Empty(report.Pending);
            Assert.Equal(5, report.DestructiveWarnings.Count);
            Assert.NotNull(report.BackupPath);
            Assert.True(report.Duration > TimeSpan.Zero);
            Assert.Equal(1, SeedHook.AfterCalls);

            // Endpoint aynı raporu gösteriyor
            var response = await app.GetTestClient().GetAsync("/api/sistem/migrations", Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;
            Assert.Equal("Staging", json.GetProperty("environment").GetString());
            var lastRun = json.GetProperty("contexts")[0].GetProperty("lastRun");
            Assert.Equal(report.BackupPath, lastRun.GetProperty("backupPath").GetString());
            Assert.Equal(5, lastRun.GetProperty("destructiveWarnings").GetArrayLength());

            // --- 4) Yedek gerçekten migration ÖNCESİ hali içeriyor mu? Geri yükleyip bakalım ---
            await using var restored = await db.RestoreCopyAsync(report.BackupPath!);
            await using var conn = new SqlConnection(restored.ConnectionString);
            await conn.OpenAsync(Ct);
            await using var cmd = new SqlCommand(
                """
                SELECT (SELECT COUNT(*) FROM __EFMigrationsHistory),
                       (SELECT TOP 1 Description FROM Products),
                       (SELECT COUNT(*) FROM sys.tables WHERE name = 'Notes')
                """, conn);
            await using var reader = await cmd.ExecuteReaderAsync(Ct);
            Assert.True(await reader.ReadAsync(Ct));
            Assert.Equal(1, reader.GetInt32(0));                       // yalnızca ilk migration
            Assert.Equal("Silinecek açıklama", reader.GetString(1));    // silinen kolonun verisi yedekte duruyor
            Assert.Equal(1, reader.GetInt32(2));                        // silinen tablo yedekte duruyor

            TryDeleteLocal(report.BackupPath);
        }

        // Güncel veritabanında ise kolon ve tablo gerçekten silinmiş olmalı
        await using var live = new SqlConnection(db.ConnectionString);
        await live.OpenAsync(Ct);
        await using var check = new SqlCommand(
            "SELECT COL_LENGTH('Products', 'Description'), (SELECT COUNT(*) FROM sys.tables WHERE name = 'Notes')", live);
        await using var r2 = await check.ExecuteReaderAsync(Ct);
        Assert.True(await r2.ReadAsync(Ct));
        Assert.True(r2.IsDBNull(0));
        Assert.Equal(0, r2.GetInt32(1));
    }

    [Fact]
    public async Task Production_environment_is_protected()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["SmartMigrator:AllowedEnvironments:0"] = "Development",
            ["SmartMigrator:AllowedEnvironments:1"] = "Staging",
        });
        builder.Services.AddDbContext<InventoryContext>(o => o.UseSqlServer(db.ConnectionString));
        builder.Services.AddSmartMigrator<InventoryContext>(builder.Configuration);
        await using var app = builder.Build();

        var report = await app.RunMigrationsAsync<InventoryContext>(Ct);

        Assert.True(report.Success);
        Assert.Contains("Production", report.SkippedReason);
        Assert.False(await db.ExistsAsync());
    }

    [Fact]
    public async Task Temporary_database_is_dropped_after_test()
    {
        string name;
        await using (var db = await SqlServerTestDatabase.CreateAsync())
        {
            name = db.Name;
            await using var sp = TestHost.Build<InventoryContext>(db.ConnectionString);
            using var scope = sp.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IMigrationRunner<InventoryContext>>().RunAsync(Ct);
            Assert.True(await db.ExistsAsync());
        }

        await using var conn = new SqlConnection(SqlServerTestDatabase.ServerConnectionStringFromEnv);
        await conn.OpenAsync(Ct);
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM sys.databases WHERE name = @n", conn);
        cmd.Parameters.AddWithValue("@n", name);
        Assert.Equal(0, (int)(await cmd.ExecuteScalarAsync(Ct))!);
    }

    private static void TryDeleteLocal(string? path)
    {
        try { if (path is not null && File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
