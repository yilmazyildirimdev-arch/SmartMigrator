using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartMigrator.Abstractions;
using SmartMigrator.Models;
using SmartMigrator.Options;
using SmartMigrator.Tests.Infrastructure;
using SmartMigrator.Tests.TestModel;
using SmartMigrator.Tests.TestModel.Inventory;

namespace SmartMigrator.Tests;

/// <summary>Faz 11: dry-run modu ve PreviewAsync.</summary>
public class DryRunTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Çağrıldığını sayan hook: dry-run'da HİÇ çağrılmamalı.</summary>
    public sealed class CountingHook : IMigrationHook<InventoryContext>
    {
        public static int Calls;
        public Task OnBeforeMigrateAsync(InventoryContext c, IReadOnlyList<string> p, CancellationToken ct) { Interlocked.Increment(ref Calls); return Task.CompletedTask; }
        public Task OnAfterMigrateAsync(InventoryContext c, MigrationReport r, CancellationToken ct) { Interlocked.Increment(ref Calls); return Task.CompletedTask; }
    }

    private static string Id(DbContext ctx, string suffix) =>
        ctx.Database.GetMigrations().Single(m => m.EndsWith(suffix, StringComparison.Ordinal));

    /// <summary>Veritabanının şemasının ve verisinin "parmak izi": dry-run öncesi ve sonrası aynı olmalı.</summary>
    private static async Task<string> SnapshotAsync(SqlServerTestDatabase db)
    {
        await using var conn = new SqlConnection(db.ConnectionString);
        await conn.OpenAsync(Ct);
        await using var cmd = new SqlCommand(
            """
            SELECT STRING_AGG(CONCAT(t.name, '.', c.name, ':', ty.name, '(', c.max_length, ',', c.is_nullable, ')'), ';')
                       WITHIN GROUP (ORDER BY t.name, c.column_id)
            FROM sys.tables t
            JOIN sys.columns c ON c.object_id = t.object_id
            JOIN sys.types ty ON ty.user_type_id = c.user_type_id;
            SELECT STRING_AGG(MigrationId, ',') FROM __EFMigrationsHistory;
            SELECT STRING_AGG(CONCAT(Id, '|', Name, '|', Description, '|', Sku), ',') FROM Products;
            """, conn);
        await using var r = await cmd.ExecuteReaderAsync(Ct);
        var parts = new List<string>();
        do { while (await r.ReadAsync(Ct)) parts.Add(r.IsDBNull(0) ? "" : r.GetString(0)); } while (await r.NextResultAsync(Ct));
        return string.Join("\n", parts);
    }

    private static async Task<int> BackupCountAsync(SqlServerTestDatabase db) =>
        (int)(await db.ScalarAsync("SELECT COUNT(*) FROM msdb.dbo.backupset WHERE database_name = @n", ("@n", db.Name)))!;

    [Fact]
    public async Task DryRun_leaves_existing_database_completely_unchanged()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var logs = new ListLoggerProvider();
        await using var sp = TestHost.Build<InventoryContext>(db.ConnectionString, o =>
        {
            o.DryRun = true;
            o.BackupBeforeMigrate = true;
            o.BackupFolder = SqlServerTestDatabase.BackupFolder;
        }, logs: logs, extra: b => b.UseSqlServerBackup().UseSqlServerHistory().AddHook<CountingHook>());

        // Canlı benzeri durum: v1 + veri
        using (var scope = sp.CreateScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<InventoryContext>();
            await ctx.GetService<IMigrator>().MigrateAsync(Id(ctx, "_InitialInventory"), cancellationToken: Ct);
            await ctx.Database.ExecuteSqlRawAsync("INSERT INTO Products (Name, Description, Sku) VALUES (N'Kalem', N'Mavi', N'KLM-1')", Ct);
        }
        var before = await SnapshotAsync(db);
        CountingHook.Calls = 0;

        MigrationReport report;
        using (var scope = sp.CreateScope())
            report = await scope.ServiceProvider.GetRequiredService<IMigrationRunner<InventoryContext>>().RunAsync(Ct);

        // Veritabanı DEĞİŞMEDİ
        Assert.Equal(before, await SnapshotAsync(db));
        Assert.Equal(0, await BackupCountAsync(db));          // yedek alınmadı
        Assert.Equal(0, CountingHook.Calls);                   // hook'lar çalışmadı
        await using (var conn = new SqlConnection(db.ConnectionString))
        {
            await conn.OpenAsync(Ct);
            await using var cmd = new SqlCommand("SELECT OBJECT_ID(N'[__SmartMigratorHistory]')", conn);
            Assert.IsType<DBNull>(await cmd.ExecuteScalarAsync(Ct)); // geçmiş yazılmadı
        }

        // Rapor: SQL ve uyarılar var
        Assert.True(report.Success, report.Error);
        Assert.True(report.IsDryRun);
        Assert.Null(report.BackupPath);
        Assert.Empty(report.AppliedThisRun);
        Assert.EndsWith("_RemoveLegacyColumns", Assert.Single(report.Pending));
        Assert.Equal(5, report.DestructiveWarnings.Count);
        Assert.NotNull(report.GeneratedSql);
        Assert.Contains("DROP TABLE [Notes]", report.GeneratedSql);
        Assert.Contains("ALTER TABLE [Products] DROP COLUMN [Description]", report.GeneratedSql);
        Assert.Contains("DELETE FROM [Products]", report.GeneratedSql);
        Assert.DoesNotContain("CREATE TABLE [Products]", report.GeneratedSql); // yalnızca v1 → v2

        // Loglandı
        Assert.Contains(logs.Entries, e => e.Id.Id == 1019 && e.Message.Contains("UYGULANMADI"));
        Assert.Contains(logs.Entries, e => e.Id.Id == 1020 && e.Message.Contains("DROP COLUMN [Description]"));
        Assert.DoesNotContain(logs.Entries, e => e.Id.Id is 1006 or 1010); // yedek/migrate başlamadı
    }

    [Fact]
    public async Task DryRun_on_missing_database_does_not_create_it()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = TestHost.Build(db.ConnectionString, o => o.DryRun = true);

        using var scope = sp.CreateScope();
        var report = await scope.ServiceProvider.GetRequiredService<IMigrationRunner<ShopContext>>().RunAsync(Ct);

        Assert.False(await db.ExistsAsync());
        Assert.True(report.IsDryRun);
        Assert.Equal(2, report.Pending.Count);
        Assert.Contains("CREATE TABLE [Customers]", report.GeneratedSql);
        Assert.Contains("ALTER TABLE [Customers] ADD [Phone]", report.GeneratedSql);
    }

    [Fact]
    public async Task DryRun_with_up_to_date_database_has_no_sql()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using (var real = TestHost.Build(db.ConnectionString))
        using (var scope = real.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IMigrationRunner<ShopContext>>().RunAsync(Ct);

        await using var sp = TestHost.Build(db.ConnectionString, o => o.DryRun = true);
        using var s2 = sp.CreateScope();
        var report = await s2.ServiceProvider.GetRequiredService<IMigrationRunner<ShopContext>>().RunAsync(Ct);

        Assert.True(report.Success);
        Assert.True(report.IsDryRun);
        Assert.Empty(report.Pending);
        Assert.Null(report.GeneratedSql);
    }

    [Fact]
    public async Task Real_run_is_not_marked_as_dry_run()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = TestHost.Build(db.ConnectionString);
        using var scope = sp.CreateScope();

        var report = await scope.ServiceProvider.GetRequiredService<IMigrationRunner<ShopContext>>().RunAsync(Ct);

        Assert.False(report.IsDryRun);
        Assert.Null(report.GeneratedSql);
    }

    [Fact]
    public async Task PreviewAsync_ignores_settings_and_changes_nothing()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        // AutoMigrate kapalı ve ortam izinli değil: RunAsync hiçbir şey yapmazdı; önizleme yine çalışmalı.
        await using var sp = TestHost.Build<InventoryContext>(db.ConnectionString, o =>
        {
            o.AutoMigrate = false;
            o.AllowedEnvironments = ["Development"];
        }, environment: "Production");
        using var scope = sp.CreateScope();

        var report = await scope.ServiceProvider.GetRequiredService<IMigrationRunner<InventoryContext>>().PreviewAsync(Ct);

        Assert.True(report.Success, report.Error);
        Assert.True(report.IsDryRun);
        Assert.Equal(2, report.Pending.Count);
        Assert.Equal(5, report.DestructiveWarnings.Count);
        Assert.Contains("CREATE TABLE [Products]", report.GeneratedSql);
        Assert.Contains("DROP TABLE [Notes]", report.GeneratedSql);
        Assert.False(await db.ExistsAsync());
    }

    [Fact]
    public async Task Preview_query_on_endpoint_returns_sql_and_warnings_without_touching_db()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddDbContext<InventoryContext>(o => o.UseSqlServer(db.ConnectionString));
        builder.Services.AddSmartMigrator<InventoryContext>(_ => { });
        await using var app = builder.Build();
        app.MapMigrationStatus("/m");
        await app.StartAsync(Ct);
        var client = app.GetTestClient();

        var response = await client.GetAsync("/m?preview=true", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var ctx = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("contexts")[0];
        Assert.True(ctx.GetProperty("isDryRun").GetBoolean());
        Assert.Equal(2, ctx.GetProperty("pending").GetArrayLength());
        Assert.Equal(5, ctx.GetProperty("destructiveWarnings").GetArrayLength());
        Assert.Contains("CREATE TABLE [Products]", ctx.GetProperty("generatedSql").GetString());
        Assert.False(await db.ExistsAsync());

        // preview parametresi olmadan normal durum yanıtı (generatedSql yok)
        var normal = JsonDocument.Parse(await client.GetStringAsync("/m", Ct)).RootElement.GetProperty("contexts")[0];
        Assert.False(normal.TryGetProperty("generatedSql", out _));
        Assert.Equal(JsonValueKind.Null, normal.GetProperty("lastRun").ValueKind); // önizleme "son çalıştırma" sayılmaz
    }
}
