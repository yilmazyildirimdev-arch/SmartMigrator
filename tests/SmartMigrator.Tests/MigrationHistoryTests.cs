using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmartMigrator.Abstractions;
using SmartMigrator.Models;
using SmartMigrator.Options;
using SmartMigrator.Services;
using SmartMigrator.SqlServer;
using SmartMigrator.Tests.Infrastructure;
using SmartMigrator.Tests.TestModel;

namespace SmartMigrator.Tests;

/// <summary>Faz 10: genişletilmiş geçmiş tablosu (__SmartMigratorHistory).</summary>
public class MigrationHistoryTests
{
    private const string DefaultTable = "__SmartMigratorHistory";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ServiceProvider Build(SqlServerTestDatabase db, Action<SmartMigratorOptions>? configure = null,
        Action<ISmartMigratorBuilder>? extra = null) =>
        TestHost.Build(db.ConnectionString, configure, extra: b =>
        {
            b.UseSqlServerHistory();
            extra?.Invoke(b);
        });

    private static async Task<MigrationReport> RunAsync(ServiceProvider sp)
    {
        using var scope = sp.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMigrationRunner<ShopContext>>().RunAsync(Ct);
    }

    private static async Task<IReadOnlyList<MigrationHistoryEntry>> HistoryAsync(ServiceProvider sp, int count = 20)
    {
        using var scope = sp.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMigrationRunner<ShopContext>>().GetHistoryAsync(count, Ct);
    }

    private static async Task<int> CountRowsAsync(SqlServerTestDatabase db, string table)
    {
        await using var conn = new SqlConnection(db.ConnectionString);
        await conn.OpenAsync(Ct);
        await using var cmd = new SqlCommand($"SELECT COUNT(*) FROM {table}", conn);
        return (int)(await cmd.ExecuteScalarAsync(Ct))!;
    }

    private static async Task ApplyFirstMigrationAsync(ServiceProvider sp)
    {
        using var scope = sp.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ShopContext>();
        await ctx.GetService<IMigrator>().MigrateAsync(ctx.Database.GetMigrations().First(), cancellationToken: Ct);
    }

    [Fact]
    public async Task Successful_run_writes_a_full_record()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = Build(db, o =>
        {
            o.BackupBeforeMigrate = true;
            o.BackupFolder = SqlServerTestDatabase.BackupFolder;
        }, b => b.UseSqlServerBackup());
        await ApplyFirstMigrationAsync(sp);

        var before = DateTime.UtcNow.AddSeconds(-5);
        var report = await RunAsync(sp);
        Assert.True(report.Success, report.Error);

        var entry = Assert.Single(await HistoryAsync(sp));
        Assert.True(entry.Id > 0);
        Assert.Equal(report.AppliedThisRun, entry.MigrationIds);
        Assert.EndsWith("_AddCustomerPhone", Assert.Single(entry.MigrationIds));
        Assert.InRange(entry.AppliedAtUtc, before, DateTime.UtcNow.AddSeconds(5));
        Assert.Equal(Environment.UserName, entry.AppliedBy);
        Assert.Equal(Environment.MachineName, entry.MachineName);
        Assert.Equal("Development", entry.EnvironmentName);
        Assert.True(entry.DurationMs > 0);
        Assert.Equal(report.BackupPath, entry.BackupPath);
        Assert.True(entry.Success);
        Assert.Null(entry.Error);
        Assert.Equal(MigrationRunner<ShopContext>.LibraryVersion, entry.LibraryVersion);
        Assert.Matches(@"^\d+\.\d+\.\d+", entry.LibraryVersion);
    }

    [Fact]
    public async Task Failed_run_writes_record_with_success_false_and_error()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = Build(db, o => o.FailOnError = true,
            b => b.AddHook<MigrationHookTests.FailingAfterHook>());

        await Assert.ThrowsAsync<SmartMigrator.Exceptions.MigrationFailedException>(() => RunAsync(sp));

        var entry = Assert.Single(await HistoryAsync(sp));
        Assert.False(entry.Success);
        Assert.Contains("seed bozuk", entry.Error);
        Assert.Equal(2, entry.MigrationIds.Count); // migration'lar uygulandı, ardından hook patladı
    }

    [Fact]
    public async Task Failure_before_migrating_records_no_applied_migrations()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = Build(db, o => o.FailOnError = false);
        await ApplyFirstMigrationAsync(sp);

        // İkinci çalıştırmada önce-hook'u patlayan bir host
        await using var failing = Build(db, o => o.FailOnError = false,
            b => b.AddHook<MigrationRunnerTests.ThrowingHook>());
        var report = await RunAsync(failing);

        Assert.False(report.Success);
        var entry = Assert.Single(await HistoryAsync(failing));
        Assert.False(entry.Success);
        Assert.Empty(entry.MigrationIds);
        Assert.Contains("Hook patladı", entry.Error);
    }

    [Fact]
    public async Task Up_to_date_and_skipped_runs_do_not_write_records()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = Build(db);

        await RunAsync(sp);   // migration uygulanır → 1 kayıt
        await RunAsync(sp);   // güncel → kayıt yok
        await using (var skipped = Build(db, o => o.AutoMigrate = false))
            await RunAsync(skipped); // atlandı → kayıt yok

        Assert.Equal(1, await CountRowsAsync(db, $"[{DefaultTable}]"));
    }

    [Fact]
    public async Task Custom_table_name_with_schema_is_used()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = Build(db, o => o.HistoryTableName = "dbo.OzelGecmis");

        await RunAsync(sp);

        Assert.Equal(1, await CountRowsAsync(db, "[dbo].[OzelGecmis]"));
        await using var conn = new SqlConnection(db.ConnectionString);
        await conn.OpenAsync(Ct);
        await using var cmd = new SqlCommand($"SELECT OBJECT_ID(N'[{DefaultTable}]')", conn);
        Assert.IsType<DBNull>(await cmd.ExecuteScalarAsync(Ct));
    }

    [Fact]
    public async Task History_table_does_not_pollute_user_model_or_migrations()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = Build(db);

        await RunAsync(sp);

        using var scope = sp.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ShopContext>();
        Assert.DoesNotContain(ctx.Model.GetEntityTypes(), e => e.GetTableName() == DefaultTable);
        Assert.Equal(2, await CountRowsAsync(db, "[__EFMigrationsHistory]"));
        Assert.False(ctx.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Reading_history_does_not_create_the_table()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = TestHost.Build(db.ConnectionString); // geçmiş KAPALI
        await RunAsync(sp);

        await using var withHistory = Build(db);
        Assert.Empty(await HistoryAsync(withHistory));

        await using var conn = new SqlConnection(db.ConnectionString);
        await conn.OpenAsync(Ct);
        await using var cmd = new SqlCommand($"SELECT OBJECT_ID(N'[{DefaultTable}]')", conn);
        Assert.IsType<DBNull>(await cmd.ExecuteScalarAsync(Ct));
    }

    [Fact]
    public async Task EnsureCreated_is_idempotent_and_recent_is_newest_first()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = TestHost.Build(db.ConnectionString);
        using var scope = sp.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ShopContext>();
        await ctx.Database.MigrateAsync(Ct);

        var store = new SqlServerMigrationHistoryStore();
        await store.EnsureCreatedAsync(ctx, DefaultTable, Ct);
        await store.EnsureCreatedAsync(ctx, DefaultTable, Ct);

        for (var i = 1; i <= 3; i++)
            await store.AddAsync(ctx, DefaultTable, new MigrationHistoryEntry(
                0, [$"M{i}"], DateTime.UtcNow, "u", "m", "Test", i, null, true, null, "1.0.0"), Ct);

        var recent = await store.GetRecentAsync(ctx, DefaultTable, 2, Ct);
        Assert.Equal(["M3", "M2"], recent.Select(r => r.MigrationIds.Single()));
    }

    [Fact]
    public async Task No_history_store_means_no_history()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = TestHost.Build(db.ConnectionString);
        await RunAsync(sp);

        using var scope = sp.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<IMigrationRunner<ShopContext>>().GetHistoryAsync(20, Ct));
    }

    [Theory]
    [InlineData("Tablo; DROP TABLE x")]
    [InlineData("[Tablo]")]
    [InlineData("a.b.c")]
    [InlineData("")]
    public void Invalid_history_table_name_fails_validation(string name)
    {
        var services = new ServiceCollection();
        services.AddDbContext<ShopContext>(o => o.UseSqlServer("Server=.;Database=Yok"));
        services.AddSmartMigrator<ShopContext>(o => o.HistoryTableName = name);
        using var sp = services.BuildServiceProvider();

        var ex = Assert.Throws<OptionsValidationException>(() =>
            sp.GetRequiredService<IOptionsMonitor<SmartMigratorOptions>>().Get(SmartMigratorNames.OptionsName<ShopContext>()));
        Assert.Contains("HistoryTableName", ex.Message);
    }

    [Theory]
    [InlineData("Tablo", "[Tablo]")]
    [InlineData("dbo.Tablo", "[dbo].[Tablo]")]
    [InlineData("a]b", "[a]]b]")]
    public void Quotes_identifiers_like_QUOTENAME(string input, string expected) =>
        Assert.Equal(expected, SqlIdentifier.QuoteMultipart(input));
}
