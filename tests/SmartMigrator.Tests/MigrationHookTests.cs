using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartMigrator.Abstractions;
using SmartMigrator.Exceptions;
using SmartMigrator.Models;
using SmartMigrator.Tests.Infrastructure;
using SmartMigrator.Tests.TestModel;

namespace SmartMigrator.Tests;

/// <summary>Faz 7: hook sistemi.</summary>
public class MigrationHookTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Hook çağrılarını kaydeden ortak günlük (DI'dan hook'lara enjekte edilir).</summary>
    public sealed class HookJournal
    {
        public ConcurrentQueue<string> Calls { get; } = new();
        public IReadOnlyList<string>? PendingSeenBefore { get; set; }
        public MigrationReport? ReportSeenAfter { get; set; }
    }

    public sealed class LateHook(HookJournal journal) : IMigrationHook<ShopContext>
    {
        public int Order => 10;
        public Task OnBeforeMigrateAsync(ShopContext c, IReadOnlyList<string> pending, CancellationToken ct) { journal.Calls.Enqueue("Late.Before"); return Task.CompletedTask; }
        public Task OnAfterMigrateAsync(ShopContext c, MigrationReport r, CancellationToken ct) { journal.Calls.Enqueue("Late.After"); return Task.CompletedTask; }
    }

    /// <summary>Order = -5: kayıt sırası sonra olsa da önce çalışır. Ayrıca seed yapar.</summary>
    public sealed class SeedHook(HookJournal journal) : IMigrationHook<ShopContext>
    {
        public int Order => -5;

        public Task OnBeforeMigrateAsync(ShopContext c, IReadOnlyList<string> pending, CancellationToken ct)
        {
            journal.Calls.Enqueue("Seed.Before");
            journal.PendingSeenBefore = pending;
            return Task.CompletedTask;
        }

        public async Task OnAfterMigrateAsync(ShopContext c, MigrationReport r, CancellationToken ct)
        {
            journal.Calls.Enqueue("Seed.After");
            journal.ReportSeenAfter = r;
            c.Customers.Add(new Customer { Name = "Ayşe", Phone = "555" }); // Phone: ikinci migration'ın kolonu
            await c.SaveChangesAsync(ct);
        }
    }

    public sealed class FailingAfterHook : IMigrationHook<ShopContext>
    {
        public Task OnBeforeMigrateAsync(ShopContext c, IReadOnlyList<string> p, CancellationToken ct) => Task.CompletedTask;
        public Task OnAfterMigrateAsync(ShopContext c, MigrationReport r, CancellationToken ct) => throw new InvalidOperationException("seed bozuk");
    }

    private static ServiceProvider Build(SqlServerTestDatabase db, HookJournal journal,
        Action<SmartMigrator.Options.SmartMigratorOptions>? configure = null, Action<ISmartMigratorBuilder>? hooks = null) =>
        TestHost.Build(db.ConnectionString, configure, extra: b =>
        {
            b.Services.AddSingleton(journal);
            (hooks ?? (x => x.AddHook<LateHook>().AddHook<SeedHook>()))(b);
        });

    private static async Task<MigrationReport> RunAsync(ServiceProvider sp)
    {
        using var scope = sp.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMigrationRunner<ShopContext>>().RunAsync(Ct);
    }

    [Fact]
    public async Task Hooks_run_in_order_with_correct_arguments_and_seed_is_persisted()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var journal = new HookJournal();
        await using var sp = Build(db, journal);

        var report = await RunAsync(sp);

        Assert.True(report.Success, report.Error);
        Assert.Equal(["Seed.Before", "Late.Before", "Seed.After", "Late.After"], journal.Calls);
        Assert.Equal(2, journal.PendingSeenBefore!.Count);
        Assert.Equal(2, journal.ReportSeenAfter!.AppliedThisRun.Count);

        using var scope = sp.CreateScope();
        var customer = await scope.ServiceProvider.GetRequiredService<ShopContext>().Customers.SingleAsync(Ct);
        Assert.Equal(("Ayşe", "555"), (customer.Name, customer.Phone));
    }

    [Fact]
    public async Task Hooks_do_not_run_when_database_is_up_to_date()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var journal = new HookJournal();
        await using var sp = Build(db, journal);

        await RunAsync(sp);
        journal.Calls.Clear();
        await RunAsync(sp);

        Assert.Empty(journal.Calls);
    }

    [Fact]
    public async Task Hooks_do_not_run_when_migration_is_skipped()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var journal = new HookJournal();
        await using var sp = Build(db, journal, o => o.AutoMigrate = false);

        await RunAsync(sp);

        Assert.Empty(journal.Calls);
    }

    [Fact]
    public async Task After_hook_failure_reports_that_migrations_were_applied()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = Build(db, new HookJournal(), o => o.FailOnError = false,
            hooks: b => b.AddHook<FailingAfterHook>());

        var report = await RunAsync(sp);

        Assert.False(report.Success);
        Assert.Equal("Migration'lar uygulandı ancak 'FailingAfterHook.OnAfterMigrateAsync' başarısız oldu: seed bozuk", report.Error);
        Assert.Equal(2, report.Applied.Count);
        Assert.Empty(report.Pending);
    }

    [Fact]
    public async Task After_hook_failure_throws_hook_exception_when_FailOnError()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = Build(db, new HookJournal(), o => o.FailOnError = true,
            hooks: b => b.AddHook<FailingAfterHook>());

        var ex = await Assert.ThrowsAsync<MigrationFailedException>(() => RunAsync(sp));

        var hookEx = Assert.IsType<MigrationHookException>(ex.InnerException);
        Assert.True(hookEx.MigrationsApplied);
        Assert.Equal("FailingAfterHook", hookEx.HookName);
    }
}
