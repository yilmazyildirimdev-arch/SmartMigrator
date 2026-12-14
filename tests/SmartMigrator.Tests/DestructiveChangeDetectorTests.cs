using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using SmartMigrator.Abstractions;
using SmartMigrator.Models;
using SmartMigrator.Services;
using SmartMigrator.Tests.Infrastructure;
using SmartMigrator.Tests.TestModel;
using SmartMigrator.Tests.TestModel.Inventory;

namespace SmartMigrator.Tests;

/// <summary>Faz 4: yıkıcı değişiklik tespiti.</summary>
public class DestructiveChangeDetectorTests
{
    // Veritabanına bağlanmadan yalnızca migration assembly'si okunur.
    private static InventoryContext Inventory() =>
        new(new DbContextOptionsBuilder<InventoryContext>().UseSqlServer("Server=.;Database=Yok").Options);

    private static ShopContext Shop() =>
        new(new DbContextOptionsBuilder<ShopContext>().UseSqlServer("Server=.;Database=Yok").Options);

    private static string Id(DbContext ctx, string suffix) =>
        ctx.Database.GetMigrations().Single(m => m.EndsWith(suffix, StringComparison.Ordinal));

    [Fact]
    public void Detects_all_destructive_operations_in_migration()
    {
        using var ctx = Inventory();
        var id = Id(ctx, "_RemoveLegacyColumns");

        var changes = new DestructiveChangeDetector().Detect(ctx, [id]);

        Assert.All(changes, c => Assert.Equal(id, c.MigrationId));
        Assert.Collection(changes,
            c => { Assert.Equal(DestructiveChangeKind.RawSql, c.Kind); Assert.Contains("DELETE FROM", c.Description); },
            c => { Assert.Equal(DestructiveChangeKind.DropTable, c.Kind); Assert.Equal("Notes", c.Table); },
            c => { Assert.Equal(DestructiveChangeKind.DropColumn, c.Kind); Assert.Equal(("Products", "Description"), (c.Table, c.Column)); },
            c => { Assert.Equal(DestructiveChangeKind.AlterColumnType, c.Kind); Assert.Equal("Sku", c.Column); Assert.Contains("nvarchar(max)' → 'nvarchar(20)", c.Description); },
            c => { Assert.Equal(DestructiveChangeKind.AlterColumnNullability, c.Kind); Assert.Equal("Barcode", c.Column); Assert.Contains("varsayılan", c.Description); });
    }

    [Fact]
    public void Initial_migration_has_no_destructive_changes()
    {
        using var ctx = Inventory();
        Assert.Empty(new DestructiveChangeDetector().Detect(ctx, [Id(ctx, "_InitialInventory")]));
    }

    [Fact]
    public void Adding_a_column_is_not_destructive()
    {
        using var ctx = Shop();
        Assert.Empty(new DestructiveChangeDetector().Detect(ctx, ctx.Database.GetMigrations()));
    }

    [Fact]
    public void Unknown_migration_ids_are_ignored()
    {
        using var ctx = Shop();
        Assert.Empty(new DestructiveChangeDetector().Detect(ctx, ["20990101000000_Yok"]));
    }

    [Fact]
    public void Message_contains_migration_id()
    {
        using var ctx = Inventory();
        var change = new DestructiveChangeDetector().Detect(ctx, [Id(ctx, "_RemoveLegacyColumns")])
            .Single(c => c.Kind == DestructiveChangeKind.DropColumn);

        Assert.Equal($"{change.MigrationId}: Products.Description kolonu ve verisi silinecek (DropColumn).", change.ToString());
    }

    [Fact]
    public async Task Runner_logs_and_reports_destructive_warnings()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var logs = new ListLoggerProvider();
        await using var sp = TestHost.Build<InventoryContext>(db.ConnectionString, logs: logs);

        // Önce yalnızca ilk migration'ı uygula ve biraz veri ekle
        using (var scope = sp.CreateScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<InventoryContext>();
            await ctx.GetService<IMigrator>().MigrateAsync(Id(ctx, "_InitialInventory"), cancellationToken: TestContext.Current.CancellationToken);
            await ctx.Database.ExecuteSqlRawAsync(
                "INSERT INTO Products (Name, Description, Sku) VALUES (N'Kalem', N'Mavi', N'KLM-1')",
                TestContext.Current.CancellationToken);
        }

        MigrationReport report;
        using (var scope = sp.CreateScope())
            report = await scope.ServiceProvider.GetRequiredService<IMigrationRunner<InventoryContext>>()
                .RunAsync(TestContext.Current.CancellationToken);

        Assert.True(report.Success, report.Error);
        Assert.Equal(5, report.DestructiveWarnings.Count);
        Assert.Contains(report.DestructiveWarnings, w => w.Contains("Products.Description kolonu"));
        Assert.Contains(report.DestructiveWarnings, w => w.Contains("Notes tablosu"));

        var warnLogs = logs.Entries.Where(e => e.Id.Id == 1005).ToList();
        Assert.Equal(5, warnLogs.Count);
        Assert.All(warnLogs, e => Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Warning, e.Level));
        Assert.Contains(logs.Entries, e => e.Id.Id == 1015 && e.Message.Contains("5 yıkıcı değişiklik"));
    }

    [Fact]
    public async Task Detector_failure_does_not_block_migration()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var logs = new ListLoggerProvider();
        await using var sp = TestHost.Build(db.ConnectionString, logs: logs,
            extra: b => b.UseDestructiveChangeDetector<BrokenDetector>());

        using var scope = sp.CreateScope();
        var report = await scope.ServiceProvider.GetRequiredService<IMigrationRunner<ShopContext>>()
            .RunAsync(TestContext.Current.CancellationToken);

        Assert.True(report.Success);
        Assert.Contains(logs.Entries, e => e.Id.Id == 1014);
    }

    public sealed class BrokenDetector : IDestructiveChangeDetector
    {
        public IReadOnlyList<DestructiveChange> Detect(DbContext context, IEnumerable<string> migrationIds) =>
            throw new InvalidOperationException("bozuk");
    }
}
