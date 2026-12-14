using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using SmartMigrator.Abstractions;
using SmartMigrator.Models;
using SmartMigrator.SqlServer;
using SmartMigrator.Tests.Infrastructure;
using SmartMigrator.Tests.TestModel;

namespace SmartMigrator.Tests;

/// <summary>Faz 5: SQL Server yedek sağlayıcısı.</summary>
public class SqlServerBackupProviderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(@"C:\SqlYedekler", @"C:\SqlYedekler\a.bak")]
    [InlineData(@"C:\SqlYedekler\", @"C:\SqlYedekler\a.bak")]
    [InlineData(@"\\sunucu\paylasim", @"\\sunucu\paylasim\a.bak")]
    [InlineData("/var/opt/mssql/backup", "/var/opt/mssql/backup/a.bak")]
    [InlineData("/var/opt/mssql/backup/", "/var/opt/mssql/backup/a.bak")]
    public void Combines_path_using_server_style_separator(string folder, string expected) =>
        Assert.Equal(expected, SqlServerBackupProvider.CombineServerPath(folder, "a.bak"));

    [Fact]
    public void UseSqlServerBackup_registers_provider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ShopContext>(o => o.UseSqlServer("Server=.;Database=Yok"));
        services.AddSmartMigrator<ShopContext>(_ => { }).UseSqlServerBackup(o => o.Compression = true);

        using var sp = services.BuildServiceProvider();
        using var scope = sp.CreateScope();
        var provider = Assert.IsType<SqlServerBackupProvider>(sp.GetRequiredService<IDatabaseBackupProvider>());
        Assert.True(provider.CanBackup(scope.ServiceProvider.GetRequiredService<ShopContext>()));
        Assert.True(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<SqlServerBackupOptions>>().Value.Compression);
    }

    private static ServiceProvider BuildWithBackup(SqlServerTestDatabase db, ListLoggerProvider logs,
        Action<SqlServerBackupOptions>? backup = null, string? folder = null, bool failOnError = true) =>
        TestHost.Build(db.ConnectionString, o =>
        {
            o.BackupBeforeMigrate = true;
            o.BackupFolder = folder ?? SqlServerTestDatabase.BackupFolder;
            o.FailOnError = failOnError;
        }, logs: logs, extra: b => b.UseSqlServerBackup(backup));

    private static async Task ApplyFirstMigrationAsync(ServiceProvider sp)
    {
        using var scope = sp.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ShopContext>();
        await ctx.GetService<IMigrator>().MigrateAsync(ctx.Database.GetMigrations().First(), cancellationToken: Ct);
    }

    private static async Task<MigrationReport> RunAsync(ServiceProvider sp)
    {
        using var scope = sp.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMigrationRunner<ShopContext>>().RunAsync(Ct);
    }

    [Fact]
    public async Task Bak_file_is_created_before_migration()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var logs = new ListLoggerProvider();
        await using var sp = BuildWithBackup(db, logs);
        await ApplyFirstMigrationAsync(sp);

        var report = await RunAsync(sp);

        Assert.True(report.Success, report.Error);
        Assert.NotNull(report.BackupPath);
        Assert.EndsWith("_premigration.bak", report.BackupPath);
        Assert.Contains(db.Name, report.BackupPath);

        // Dosya sunucuda var ve geçerli bir yedek mi?
        await db.ScalarAsync("RESTORE VERIFYONLY FROM DISK = @p", ("@p", report.BackupPath!));

        // msdb geçmişinde COPY_ONLY olarak görünmeli
        var copyOnly = await db.ScalarAsync(
            """
            SELECT TOP 1 bs.is_copy_only
            FROM msdb.dbo.backupset bs
            JOIN msdb.dbo.backupmediafamily mf ON mf.media_set_id = bs.media_set_id
            WHERE mf.physical_device_name = @p
            """, ("@p", report.BackupPath!));
        Assert.Equal(true, copyOnly);

        // Yedekte yalnızca ilk migration olmalı: yedek, migration'dan ÖNCE alınmış
        var order = logs.Entries.Select(e => e.Id.Id).ToList();
        Assert.True(order.IndexOf(1007) < order.IndexOf(1010), "Yedek migration'dan önce alınmalı");

        TryDeleteLocal(report.BackupPath);
    }

    [Fact]
    public async Task No_backup_when_database_does_not_exist_yet()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var logs = new ListLoggerProvider();
        await using var sp = BuildWithBackup(db, logs);

        var report = await RunAsync(sp);

        Assert.True(report.Success, report.Error);
        Assert.Null(report.BackupPath);
        Assert.Contains(logs.Entries, e => e.Id.Id == 1008);
    }

    [Fact]
    public async Task Verify_option_runs_restore_verifyonly()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var logs = new ListLoggerProvider();
        await using var sp = BuildWithBackup(db, logs, b => b.Verify = true);
        await ApplyFirstMigrationAsync(sp);

        var report = await RunAsync(sp);

        Assert.True(report.Success, report.Error);
        Assert.Contains(logs.Entries, e => e.Id.Id == 1101);
        TryDeleteLocal(report.BackupPath);
    }

    [Fact]
    public async Task Failed_backup_prevents_migration()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var isWindows = (string?)await db.ScalarAsync("SELECT host_platform FROM sys.dm_os_host_info") == "Windows";
        var badFolder = isWindows ? @"Q:\SmartMigratorYok\alt" : "/smartmigrator-yok/alt";

        await using var sp = BuildWithBackup(db, new ListLoggerProvider(),
            b => b.CreateFolderIfMissing = false, folder: badFolder, failOnError: false);
        await ApplyFirstMigrationAsync(sp);

        var report = await RunAsync(sp);

        Assert.False(report.Success);
        Assert.Null(report.BackupPath);
        Assert.Single(report.Pending); // ikinci migration uygulanmamalı
    }

    private static void TryDeleteLocal(string? path)
    {
        // LocalDB aynı makinede çalıştığından yedek dosyası yerelde silinebilir; uzak sunucuda sessizce geçilir.
        try { if (path is not null && File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
