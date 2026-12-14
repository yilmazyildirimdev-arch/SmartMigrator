using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartMigrator.Abstractions;
using SmartMigrator.Exceptions;
using SmartMigrator.Models;
using SmartMigrator.SqlServer;
using SmartMigrator.Tests.Infrastructure;
using SmartMigrator.Tests.TestModel;
using SmartMigrator.Tests.TestModel.Bank;

namespace SmartMigrator.Tests;

/// <summary>Faz 12: yedekten geri dönüş (restore) komutu.</summary>
public class RestoreCommandTests
{
    private const string RestoreMessage = "Geri dönmek için aşağıdaki komutu SQL Server Management Studio'da çalıştırın:";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SqlServerBackupProvider Provider() =>
        new(Microsoft.Extensions.Options.Options.Create(new SqlServerBackupOptions()), NullLogger<SqlServerBackupProvider>.Instance);

    [Fact]
    public void Builds_restore_command_in_expected_form()
    {
        var cmd = Provider().BuildRestoreCommand("Uygulama", @"C:\SqlYedekler\Uygulama.bak");

        Assert.Equal(
            string.Join(Environment.NewLine,
                "USE [master];",
                "ALTER DATABASE [Uygulama] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;",
                @"RESTORE DATABASE [Uygulama] FROM DISK = N'C:\SqlYedekler\Uygulama.bak' WITH REPLACE;",
                "ALTER DATABASE [Uygulama] SET MULTI_USER;"),
            cmd);
    }

    [Fact]
    public void Escapes_database_name_and_path()
    {
        var cmd = Provider().BuildRestoreCommand("Kötü]Ad; DROP DATABASE x--", @"C:\Yedek\O'Brien.bak");

        Assert.Contains("ALTER DATABASE [Kötü]]Ad; DROP DATABASE x--] SET SINGLE_USER", cmd);
        Assert.Contains(@"FROM DISK = N'C:\Yedek\O''Brien.bak' WITH REPLACE;", cmd);
    }

    [Fact]
    public void Providers_without_support_return_null_by_default()
    {
        IDatabaseBackupProvider custom = new NoRestoreProvider();
        Assert.Null(custom.BuildRestoreCommand("Db", "/x.bak"));
    }

    private sealed class NoRestoreProvider : IDatabaseBackupProvider
    {
        public Task<string> BackupAsync(DbContext context, string folder, CancellationToken ct = default) => Task.FromResult("/x.bak");
    }

    private static async Task<(decimal Total, int Migrations)> ReadStateAsync(SqlServerTestDatabase db)
    {
        await using var conn = new SqlConnection(db.ConnectionString);
        await conn.OpenAsync(Ct);
        await using var cmd = new SqlCommand(
            "SELECT (SELECT SUM(Balance) FROM Accounts), (SELECT COUNT(*) FROM __EFMigrationsHistory)", conn);
        await using var r = await cmd.ExecuteReaderAsync(Ct);
        await r.ReadAsync(Ct);
        return (r.GetDecimal(0), r.GetInt32(1));
    }

    [Fact]
    public async Task Failed_migration_logs_restore_command_and_running_it_restores_the_database()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var logs = new ListLoggerProvider();
        await using var sp = TestHost.Build<BankContext>(db.ConnectionString, o =>
        {
            o.BackupBeforeMigrate = true;
            o.BackupFolder = SqlServerTestDatabase.BackupFolder;
            o.FailOnError = true;
        }, logs: logs, extra: b => b.UseSqlServerBackup().UseSqlServerHistory());

        // Canlı durum: v1 + gerçek bakiyeler
        using (var scope = sp.CreateScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<BankContext>();
            await ctx.GetService<IMigrator>().MigrateAsync(ctx.Database.GetMigrations().First(), cancellationToken: Ct);
            ctx.Accounts.AddRange(new Account { Owner = "Ayşe", Balance = 1500m }, new Account { Owner = "Mehmet", Balance = 250.75m });
            await ctx.SaveChangesAsync(Ct);
        }
        Assert.Equal((1750.75m, 1), await ReadStateAsync(db));

        // Yeni sürüm: bozuk migration → yedek alınır, migration patlar
        MigrationFailedException ex;
        using (var scope = sp.CreateScope())
            ex = await Assert.ThrowsAsync<MigrationFailedException>(() =>
                scope.ServiceProvider.GetRequiredService<IMigrationRunner<BankContext>>().RunAsync(Ct));

        var report = ex.Report;
        Assert.False(report.Success);
        Assert.Contains("Bilerek hata veren migration", report.Error);
        Assert.NotNull(report.BackupPath);
        Assert.Equal(Provider().BuildRestoreCommand(db.Name, report.BackupPath!), report.RestoreCommand);

        // Veri bozuldu (migration transaction dışında bakiyeleri sıfırladı)
        Assert.Equal((0m, 1), await ReadStateAsync(db));

        // Log: Error seviyesinde açık mesaj + komut
        var hint = Assert.Single(logs.Entries, e => e.Id.Id == 1022);
        Assert.Equal(LogLevel.Error, hint.Level);
        Assert.Contains(RestoreMessage, hint.Message);
        Assert.Contains(report.RestoreCommand!, hint.Message);

        // Geçmiş tablosu: komut orada da var
        using (var scope = sp.CreateScope())
        {
            var entry = Assert.Single(await scope.ServiceProvider.GetRequiredService<IMigrationRunner<BankContext>>().GetHistoryAsync(5, Ct));
            Assert.False(entry.Success);
            Assert.Equal(report.RestoreCommand, entry.RestoreCommand);
        }

        // Komut ELLE çalıştırılır (SSMS'te yapılacağı gibi, master üzerinde)
        SqlConnection.ClearAllPools();
        await using (var conn = new SqlConnection(db.ServerConnectionString))
        {
            await conn.OpenAsync(Ct);
            await using var restore = new SqlCommand(report.RestoreCommand, conn) { CommandTimeout = 120 };
            await restore.ExecuteNonQueryAsync(Ct);
        }

        // Veritabanı eski haline döndü: bakiyeler geri geldi, yalnızca v1 migration'ı var, çok kullanıcılı mod
        Assert.Equal((1750.75m, 1), await ReadStateAsync(db));
        Assert.Equal("MULTI_USER", (string?)await db.ScalarAsync(
            "SELECT user_access_desc FROM sys.databases WHERE name = @n", ("@n", db.Name)));
    }

    [Fact]
    public async Task Successful_run_with_backup_has_restore_command_but_no_error_log()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var logs = new ListLoggerProvider();
        await using var sp = TestHost.Build(db.ConnectionString, o =>
        {
            o.BackupBeforeMigrate = true;
            o.BackupFolder = SqlServerTestDatabase.BackupFolder;
        }, logs: logs, extra: b => b.UseSqlServerBackup().UseSqlServerHistory());

        using (var scope = sp.CreateScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<ShopContext>();
            await ctx.GetService<IMigrator>().MigrateAsync(ctx.Database.GetMigrations().First(), cancellationToken: Ct);
        }

        MigrationReport report;
        using (var scope = sp.CreateScope())
            report = await scope.ServiceProvider.GetRequiredService<IMigrationRunner<ShopContext>>().RunAsync(Ct);

        Assert.True(report.Success, report.Error);
        Assert.NotNull(report.RestoreCommand);
        Assert.Contains($"RESTORE DATABASE [{db.Name}]", report.RestoreCommand);
        Assert.DoesNotContain(logs.Entries, e => e.Id.Id == 1022);

        using var s2 = sp.CreateScope();
        var entry = Assert.Single(await s2.ServiceProvider.GetRequiredService<IMigrationRunner<ShopContext>>().GetHistoryAsync(5, Ct));
        Assert.Equal(report.RestoreCommand, entry.RestoreCommand);
    }

    [Fact]
    public async Task Failure_without_backup_has_no_restore_command()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        var logs = new ListLoggerProvider();
        await using var sp = TestHost.Build<BankContext>(db.ConnectionString, o => o.FailOnError = false, logs: logs);

        MigrationReport report;
        using (var scope = sp.CreateScope())
            report = await scope.ServiceProvider.GetRequiredService<IMigrationRunner<BankContext>>().RunAsync(Ct);

        Assert.False(report.Success);
        Assert.Null(report.BackupPath);
        Assert.Null(report.RestoreCommand);
        Assert.DoesNotContain(logs.Entries, e => e.Id.Id == 1022);
    }

    [Fact]
    public async Task Old_history_table_without_RestoreCommand_column_is_upgraded()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var sp = TestHost.Build(db.ConnectionString);
        using var scope = sp.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ShopContext>();
        await ctx.Database.MigrateAsync(Ct);

        // Faz 10'daki (RestoreCommand kolonu olmayan) şema + eski bir kayıt
        await ctx.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE [__SmartMigratorHistory] (
                [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK___SmartMigratorHistory] PRIMARY KEY,
                [MigrationIds] nvarchar(max) NOT NULL, [AppliedAtUtc] datetime2 NOT NULL,
                [AppliedBy] nvarchar(256) NOT NULL, [MachineName] nvarchar(256) NOT NULL,
                [EnvironmentName] nvarchar(64) NOT NULL, [DurationMs] bigint NOT NULL,
                [BackupPath] nvarchar(1024) NULL, [Success] bit NOT NULL, [Error] nvarchar(max) NULL,
                [LibraryVersion] nvarchar(32) NOT NULL);
            INSERT INTO [__SmartMigratorHistory] VALUES (N'Eski', SYSUTCDATETIME(), N'u', N'm', N'Dev', 1, NULL, 1, NULL, N'1.0.0');
            """, Ct);

        var store = new SqlServerMigrationHistoryStore();

        // Eski şemada okuma çalışır (tabloya dokunmadan)
        var old = Assert.Single(await store.GetRecentAsync(ctx, "__SmartMigratorHistory", 10, Ct));
        Assert.Null(old.RestoreCommand);

        // Yazma, kolonu ekler
        await store.AddAsync(ctx, "__SmartMigratorHistory", new MigrationHistoryEntry(
            0, ["Yeni"], DateTime.UtcNow, "u", "m", "Dev", 2, "/y.bak", false, "hata", "1.1.0", "RESTORE ..."), Ct);

        var all = await store.GetRecentAsync(ctx, "__SmartMigratorHistory", 10, Ct);
        Assert.Equal(["Yeni", "Eski"], all.Select(e => e.MigrationIds.Single()));
        Assert.Equal("RESTORE ...", all[0].RestoreCommand);
        Assert.Null(all[1].RestoreCommand);
    }
}
