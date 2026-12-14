using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using SmartMigrator.Abstractions;
using SmartMigrator.Exceptions;
using SmartMigrator.Models;
using SmartMigrator.Tests.Infrastructure;
using SmartMigrator.Tests.TestModel;

namespace SmartMigrator.Tests;

/// <summary>Faz 3: MigrationRunner akışı (gerçek SQL Server / LocalDB üzerinde).</summary>
public class MigrationRunnerTests
{
    private const string Initial = "InitialCreate";
    private const string Phone = "AddCustomerPhone";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<MigrationReport> RunAsync(ServiceProvider sp)
    {
        using var scope = sp.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMigrationRunner<ShopContext>>().RunAsync(Ct);
    }

    [Fact]
    public async Task Empty_database_is_created_and_all_migrations_applied()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var logs = new ListLoggerProvider();
        await using var sp = TestHost.Build(db.ConnectionString, logs: logs);

        var report = await RunAsync(sp);

        Assert.True(report.Success, report.Error);
        Assert.Null(report.SkippedReason);
        Assert.Empty(report.Pending);
        Assert.Equal(2, report.Applied.Count);
        Assert.Equal(2, report.AppliedThisRun.Count);
        Assert.EndsWith(Initial, report.AppliedThisRun[0]);
        Assert.EndsWith(Phone, report.AppliedThisRun[1]);
        Assert.True(report.Duration > TimeSpan.Zero);
        Assert.True(await db.ExistsAsync());

        // Log'da bekleyen liste ve süre görünmeli
        Assert.Contains(logs.Entries, e => e.Id.Id == 1004 && e.Message.Contains("2 bekleyen migration") && e.Message.Contains(Phone));
        Assert.Contains(logs.Entries, e => e.Id.Id == 1011 && e.Message.Contains(" ms içinde uygulandı"));
    }

    [Fact]
    public async Task Second_run_reports_up_to_date()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var logs = new ListLoggerProvider();
        await using var sp = TestHost.Build(db.ConnectionString, logs: logs);

        await RunAsync(sp);
        var report = await RunAsync(sp);

        Assert.True(report.Success);
        Assert.Empty(report.AppliedThisRun);
        Assert.Empty(report.Pending);
        Assert.Equal(2, report.Applied.Count);
        Assert.Contains(logs.Entries, e => e.Id.Id == 1003 && e.Message.Contains("güncel"));
    }

    [Fact]
    public async Task Only_remaining_migrations_are_applied()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = TestHost.Build(db.ConnectionString);

        using (var scope = sp.CreateScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<ShopContext>();
            await ctx.GetService<IMigrator>().MigrateAsync(ctx.Database.GetMigrations().First(), cancellationToken: Ct);
        }

        var report = await RunAsync(sp);

        Assert.True(report.Success);
        var only = Assert.Single(report.AppliedThisRun);
        Assert.EndsWith(Phone, only);
    }

    [Fact]
    public async Task AutoMigrate_disabled_skips_without_touching_database()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var logs = new ListLoggerProvider();
        await using var sp = TestHost.Build(db.ConnectionString, o => o.AutoMigrate = false, logs: logs);

        var report = await RunAsync(sp);

        Assert.True(report.Success);
        Assert.NotNull(report.SkippedReason);
        Assert.False(await db.ExistsAsync());
        Assert.Contains(logs.Entries, e => e.Id.Id == 1001);
    }

    [Fact]
    public async Task Disallowed_environment_skips_without_touching_database()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var logs = new ListLoggerProvider();
        await using var sp = TestHost.Build(db.ConnectionString,
            o => o.AllowedEnvironments = ["Development", "Staging"], environment: "Production", logs: logs);

        var report = await RunAsync(sp);

        Assert.True(report.Success);
        Assert.Contains("Production", report.SkippedReason);
        Assert.False(await db.ExistsAsync());
        Assert.Contains(logs.Entries, e => e.Id.Id == 1002 && e.Message.Contains("Development, Staging"));
    }

    [Fact]
    public async Task GetStatus_lists_pending_without_creating_database()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = TestHost.Build(db.ConnectionString);
        using var scope = sp.CreateScope();

        var report = await scope.ServiceProvider.GetRequiredService<IMigrationRunner<ShopContext>>().GetStatusAsync(Ct);

        Assert.True(report.Success);
        Assert.Empty(report.Applied);
        Assert.Equal(2, report.Pending.Count);
        Assert.False(await db.ExistsAsync());
    }

    [Fact]
    public async Task Failure_throws_when_FailOnError_is_true()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = TestHost.Build(db.ConnectionString, o => o.FailOnError = true,
            extra: b => b.AddHook<ThrowingHook>());

        var ex = await Assert.ThrowsAsync<MigrationFailedException>(() => RunAsync(sp));

        Assert.False(ex.Report.Success);
        Assert.Contains("Hook patladı", ex.Report.Error);
        Assert.Equal(2, ex.Report.Pending.Count);
    }

    [Fact]
    public async Task Failure_is_reported_when_FailOnError_is_false()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var logs = new ListLoggerProvider();
        await using var sp = TestHost.Build(db.ConnectionString, o => o.FailOnError = false, logs: logs,
            extra: b => b.AddHook<ThrowingHook>());

        var report = await RunAsync(sp);

        Assert.False(report.Success);
        Assert.Contains("Hook patladı", report.Error);
        Assert.Contains(logs.Entries, e => e.Id.Id == 1012);
        Assert.Contains(logs.Entries, e => e.Id.Id == 1013);
    }

    [Fact]
    public async Task Backup_requested_without_provider_fails_before_migrating()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = TestHost.Build(db.ConnectionString, o =>
        {
            o.BackupBeforeMigrate = true;
            o.BackupFolder = "/tmp";
            o.FailOnError = false;
        });

        using (var scope = sp.CreateScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<ShopContext>();
            await ctx.GetService<IMigrator>().MigrateAsync(ctx.Database.GetMigrations().First(), cancellationToken: Ct);
        }

        var report = await RunAsync(sp);

        Assert.False(report.Success);
        Assert.Contains("yedek sağlayıcısı", report.Error);
        Assert.Single(report.Pending); // ikinci migration uygulanmamış olmalı
    }

    public sealed class ThrowingHook : IMigrationHook<ShopContext>
    {
        public Task OnBeforeMigrateAsync(ShopContext context, IReadOnlyList<string> pending, CancellationToken ct) =>
            throw new InvalidOperationException("Hook patladı");

        public Task OnAfterMigrateAsync(ShopContext context, MigrationReport report, CancellationToken ct) => Task.CompletedTask;
    }
}
