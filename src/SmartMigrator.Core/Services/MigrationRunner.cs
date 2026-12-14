using System.Diagnostics;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartMigrator.Abstractions;
using SmartMigrator.Exceptions;
using SmartMigrator.Logging;
using SmartMigrator.Models;
using SmartMigrator.Options;

namespace SmartMigrator.Services;

/// <summary>Varsayılan <see cref="IMigrationRunner{TContext}"/> uygulaması.</summary>
public sealed class MigrationRunner<TContext> : IMigrationRunner<TContext> where TContext : DbContext
{
    private static readonly string ContextName = typeof(TContext).Name;

    /// <summary>Geçmiş kayıtlarına yazılan kütüphane sürümü (ör. "1.1.0").</summary>
    public static string LibraryVersion { get; } =
        (typeof(MigrationRunner<>).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
         ?? typeof(MigrationRunner<>).Assembly.GetName().Version?.ToString() ?? "0.0.0").Split('+')[0];

    private readonly TContext _context;
    private readonly SmartMigratorOptions _options;
    private readonly ILogger<MigrationRunner<TContext>> _logger;
    private readonly IReadOnlyList<IMigrationHook<TContext>> _hooks;
    private readonly IDatabaseBackupProvider? _backupProvider;
    private readonly IDestructiveChangeDetector _detector;
    private readonly IMigrationReportStore? _store;
    private readonly IMigrationHistoryStore? _history;
    private readonly string _environmentName;

    /// <summary>Yeni bir runner oluşturur; bağımlılıklar DI tarafından sağlanır.</summary>
    public MigrationRunner(
        TContext context,
        IOptionsMonitor<SmartMigratorOptions> options,
        ILogger<MigrationRunner<TContext>> logger,
        IEnumerable<IMigrationHook<TContext>> hooks,
        IHostEnvironment? environment = null,
        IDatabaseBackupProvider? backupProvider = null,
        IDestructiveChangeDetector? detector = null,
        IMigrationReportStore? store = null,
        IMigrationHistoryStore? history = null)
    {
        _history = history;
        _store = store;
        _detector = detector ?? new DestructiveChangeDetector();
        _context = context;
        _options = options.Get(SmartMigratorNames.OptionsName<TContext>());
        _logger = logger;
        // Order'a göre sırala; eşitlerde kayıt sırası korunur (OrderBy kararlıdır).
        _hooks = hooks.OrderBy(h => h.Order).ToList();
        _backupProvider = backupProvider;
        _environmentName = environment?.EnvironmentName
            ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
            ?? Environments.Production;
    }

    /// <summary>Etkin ayarlar.</summary>
    public SmartMigratorOptions Options => _options;

    /// <summary>Çalışılan ortam adı.</summary>
    public string EnvironmentName => _environmentName;

    /// <inheritdoc />
    public async Task<MigrationReport> GetStatusAsync(CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var (applied, pending) = await ReadMigrationsAsync(ct);
            return new MigrationReport(applied, pending, [], null, sw.Elapsed, true, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new MigrationReport([], [], [], null, sw.Elapsed, false, ex.Message);
        }
    }

    /// <inheritdoc />
    public async Task<MigrationReport> PreviewAsync(CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var (applied, pending) = await ReadMigrationsAsync(ct);
            var warnings = pending.Count > 0 ? DetectDestructiveChanges(pending) : [];
            var sql = GenerateSql(applied, pending);
            Log.Previewed(_logger, ContextName, pending.Count, warnings.Count);
            return new MigrationReport(applied, pending, warnings, null, sw.Elapsed, true, null)
            {
                IsDryRun = true,
                GeneratedSql = sql,
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new MigrationReport([], [], [], null, sw.Elapsed, false, ex.Message) { IsDryRun = true };
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MigrationHistoryEntry>> GetHistoryAsync(int count = 20, CancellationToken ct = default)
    {
        if (_history is null || !_history.CanStore(_context) || count <= 0)
            return [];
        if (!await DatabaseExistsAsync(ct))
            return [];
        return await _history.GetRecentAsync(_context, _options.HistoryTableName, count, ct);
    }

    /// <inheritdoc />
    public async Task<MigrationReport> RunAsync(CancellationToken ct = default)
    {
        try
        {
            var report = await RunCoreAsync(ct);
            if (_options.DryRun)
                report = report with { IsDryRun = true };
            _store?.Save(typeof(TContext), report);
            return report;
        }
        catch (MigrationFailedException ex)
        {
            _store?.Save(typeof(TContext), ex.Report);
            throw;
        }
    }

    private async Task<MigrationReport> RunCoreAsync(CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        Log.Starting(_logger, ContextName, _environmentName);

        // 1) AutoMigrate kapalıysa çık
        if (!_options.AutoMigrate)
        {
            Log.AutoMigrateDisabled(_logger, ContextName);
            return Skipped("AutoMigrate kapalı.", sw.Elapsed);
        }

        // 2) Ortam koruması
        if (!_options.IsEnvironmentAllowed(_environmentName))
        {
            var allowed = _options.AllowedEnvironments.Length == 0 ? "(yok)" : string.Join(", ", _options.AllowedEnvironments);
            Log.EnvironmentNotAllowed(_logger, ContextName, _environmentName, allowed);
            return Skipped($"'{_environmentName}' ortamında otomatik migration'a izin verilmiyor.", sw.Elapsed);
        }

        IReadOnlyList<string> applied = [];
        IReadOnlyList<string> pending = [];
        IReadOnlyList<string> pendingBefore = [];
        IReadOnlyList<string> warnings = [];
        string? backupPath = null;
        string? restoreCommand = null;

        try
        {
            // 3) Bekleyen migration'lar
            (applied, pending) = await ReadMigrationsAsync(ct);
            if (pending.Count == 0)
            {
                Log.UpToDate(_logger, ContextName, applied.Count);
                return new MigrationReport(applied, [], [], null, sw.Elapsed, true, null);
            }
            pendingBefore = pending;
            Log.PendingFound(_logger, ContextName, pending.Count, string.Join(", ", pending));

            // 4) Yıkıcı değişiklik tespiti
            warnings = DetectDestructiveChanges(pending);
            foreach (var w in warnings)
                Log.DestructiveChange(_logger, ContextName, w);
            if (warnings.Count > 0)
                Log.DestructiveSummary(_logger, ContextName, warnings.Count);

            // DRY-RUN: yalnızca SQL üret ve dur (yedek, hook, migrate, geçmiş YOK)
            if (_options.DryRun)
            {
                var sql = GenerateSql(applied, pending) ?? "";
                Log.DryRunCompleted(_logger, ContextName, pending.Count, sql.Length);
                Log.DryRunSql(_logger, ContextName, sql);
                return new MigrationReport(applied, pending, warnings, null, sw.Elapsed, true, null)
                {
                    IsDryRun = true,
                    GeneratedSql = sql,
                };
            }

            // 5) Yedek
            if (_options.BackupBeforeMigrate)
            {
                backupPath = await BackupAsync(ct);
                restoreCommand = BuildRestoreCommand(backupPath);
            }

            // 6) Önce-hook'ları
            foreach (var hook in _hooks)
                await RunHookAsync(hook, nameof(IMigrationHook<TContext>.OnBeforeMigrateAsync), migrationsApplied: false,
                    () => hook.OnBeforeMigrateAsync(_context, pending, ct));

            // 7) Migrate
            var migrateSw = Stopwatch.StartNew();
            await MigrateAsync(ct);
            migrateSw.Stop();

            var (appliedAfter, pendingAfter) = await ReadMigrationsAsync(ct);
            var appliedNow = pending.Where(appliedAfter.Contains).ToList();
            Log.Migrated(_logger, ContextName, appliedNow.Count, migrateSw.ElapsedMilliseconds, string.Join(", ", appliedNow));

            var report = new MigrationReport(appliedAfter, pendingAfter, warnings, backupPath, sw.Elapsed, true, null)
            {
                AppliedThisRun = appliedNow,
                RestoreCommand = restoreCommand,
            };

            // 8) Sonra-hook'ları
            foreach (var hook in _hooks)
                await RunHookAsync(hook, nameof(IMigrationHook<TContext>.OnAfterMigrateAsync), migrationsApplied: true,
                    () => hook.OnAfterMigrateAsync(_context, report, ct));

            // 9) Süre, geçmiş kaydı ve rapor
            report = report with { Duration = sw.Elapsed };
            await WriteHistoryAsync(report);
            return report;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Log.Failed(_logger, ex, ContextName, sw.ElapsedMilliseconds);

            // Hata anındaki durumu olabildiğince doğru raporla
            try { (applied, pending) = await ReadMigrationsAsync(CancellationToken.None); }
            catch { /* veritabanına ulaşılamıyorsa son bilinen durum kullanılır */ }

            var failed = new MigrationReport(applied, pending, warnings, backupPath, sw.Elapsed, false, ex.Message)
            {
                AppliedThisRun = pendingBefore.Where(applied.Contains).ToList(),
                RestoreCommand = restoreCommand,
            };

            // Yedek varsa geri dönüş komutunu açıkça göster (otomatik geri yükleme YAPILMAZ: canlıda tehlikeli).
            if (backupPath is not null && restoreCommand is not null)
                Log.RestoreHint(_logger, ContextName, backupPath, restoreCommand);
            await WriteHistoryAsync(failed);

            if (_options.FailOnError)
                throw new MigrationFailedException(failed, ex);

            Log.FailureSuppressed(_logger, ContextName);
            return failed;
        }
    }

    private async Task RunHookAsync(IMigrationHook<TContext> hook, string stage, bool migrationsApplied, Func<Task> invoke)
    {
        var name = hook.GetType().Name;
        Log.HookRunning(_logger, ContextName, name, stage);
        var sw = Stopwatch.StartNew();
        try
        {
            await invoke();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new MigrationHookException(name, stage, migrationsApplied, ex);
        }
        Log.HookCompleted(_logger, ContextName, name, stage, sw.ElapsedMilliseconds);
    }

    /// <summary>
    /// Geçmiş tablosuna kayıt yazar. Hata migration sonucunu DEĞİŞTİRMEZ; yalnızca uyarı loglanır
    /// (ör. veritabanı hiç oluşturulamadıysa yazacak yer yoktur).
    /// </summary>
    private async Task WriteHistoryAsync(MigrationReport report)
    {
        if (_history is null || _options.DryRun || !_history.CanStore(_context))
            return;

        var entry = new MigrationHistoryEntry(
            Id: 0,
            MigrationIds: report.AppliedThisRun,
            AppliedAtUtc: DateTime.UtcNow,
            AppliedBy: Environment.UserName,
            MachineName: Environment.MachineName,
            EnvironmentName: _environmentName,
            DurationMs: (long)report.Duration.TotalMilliseconds,
            BackupPath: report.BackupPath,
            Success: report.Success,
            Error: report.Error,
            LibraryVersion: LibraryVersion,
            RestoreCommand: report.RestoreCommand);
        try
        {
            // İptal edilmiş bir çalıştırmanın bile kaydı yazılabilsin diye çağıranın token'ı kullanılmaz.
            await _history.AddAsync(_context, _options.HistoryTableName, entry, CancellationToken.None);
            Log.HistoryWritten(_logger, ContextName, _options.HistoryTableName, report.Success);
        }
        catch (Exception ex)
        {
            Log.HistoryFailed(_logger, ex, ContextName, _options.HistoryTableName);
        }
    }

    /// <summary>
    /// Son uygulanan migration'dan son bekleyen migration'a kadar çalıştırılacak SQL'i üretir.
    /// Veritabanı yoksa script en baştan başlar (CREATE DATABASE içermez).
    /// </summary>
    private string? GenerateSql(IReadOnlyList<string> applied, IReadOnlyList<string> pending)
    {
        if (pending.Count == 0)
            return null;
        var migrator = _context.GetService<IMigrator>();
        return migrator.GenerateScript(fromMigration: applied.Count > 0 ? applied[^1] : null, toMigration: pending[^1]);
    }

    private string? BuildRestoreCommand(string? backupPath)
    {
        if (backupPath is null || _backupProvider is null)
            return null;
        var databaseName = _context.Database.GetDbConnection().Database;
        return string.IsNullOrEmpty(databaseName) ? null : _backupProvider.BuildRestoreCommand(databaseName, backupPath);
    }

    private MigrationReport Skipped(string reason, TimeSpan elapsed) =>
        MigrationReport.Empty with { Duration = elapsed, SkippedReason = reason };

    private async Task<(IReadOnlyList<string> Applied, IReadOnlyList<string> Pending)> ReadMigrationsAsync(CancellationToken ct)
    {
        var db = _context.Database;
        // Veritabanı yoksa GetAppliedMigrations hata verir; bu durumda hepsi bekliyor sayılır.
        var exists = await DatabaseExistsAsync(ct);
        IReadOnlyList<string> applied = exists ? (await db.GetAppliedMigrationsAsync(ct)).ToList() : [];
        IReadOnlyList<string> pending = db.GetMigrations().Except(applied).ToList();
        return (applied, pending);
    }

    private Task<bool> DatabaseExistsAsync(CancellationToken ct) =>
        _context.GetService<IRelationalDatabaseCreator>().ExistsAsync(ct);

    private IReadOnlyList<string> DetectDestructiveChanges(IReadOnlyList<string> pending)
    {
        try
        {
            return _detector.Detect(_context, pending).Select(c => c.ToString()).ToList();
        }
        catch (Exception ex)
        {
            // Tespit yalnızca uyarı amaçlıdır; başarısız olması migration'ı engellemez.
            Log.DetectionFailed(_logger, ex, ContextName);
            return [];
        }
    }

    private async Task<string?> BackupAsync(CancellationToken ct)
    {
        if (!await DatabaseExistsAsync(ct))
        {
            Log.BackupSkippedNoDatabase(_logger, ContextName);
            return null;
        }

        if (_backupProvider is null || !_backupProvider.CanBackup(_context))
            throw new InvalidOperationException(
                "BackupBeforeMigrate açık ancak bu veritabanı için kayıtlı bir yedek sağlayıcısı yok. " +
                "Örn. .UseSqlServerBackup() çağırın ya da BackupBeforeMigrate'i kapatın.");

        var folder = _options.BackupFolder!;
        Log.BackupStarting(_logger, ContextName, folder);
        var sw = Stopwatch.StartNew();
        var db = _context.Database;
        var previousTimeout = db.GetCommandTimeout();
        db.SetCommandTimeout(_options.CommandTimeoutSeconds);
        string path;
        try
        {
            path = await _backupProvider.BackupAsync(_context, folder, ct);
        }
        finally
        {
            db.SetCommandTimeout(previousTimeout);
        }
        Log.BackupCompleted(_logger, ContextName, path, sw.ElapsedMilliseconds);
        return path;
    }

    private async Task MigrateAsync(CancellationToken ct)
    {
        var db = _context.Database;
        var previousTimeout = db.GetCommandTimeout();
        db.SetCommandTimeout(_options.CommandTimeoutSeconds);
        Log.Migrating(_logger, ContextName, _options.CommandTimeoutSeconds);
        try
        {
            await db.MigrateAsync(ct);
        }
        finally
        {
            db.SetCommandTimeout(previousTimeout);
        }
    }
}
