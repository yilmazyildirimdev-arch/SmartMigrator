using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartMigrator.Abstractions;
using SmartMigrator.Models;
using SmartMigrator.Options;

namespace SmartMigrator.Services;

/// <summary>Varsayılan <see cref="IMigrationRunner{TContext}"/> uygulaması.</summary>
public sealed class MigrationRunner<TContext> : IMigrationRunner<TContext> where TContext : DbContext
{
    private readonly TContext _context;
    private readonly SmartMigratorOptions _options;
    private readonly ILogger<MigrationRunner<TContext>> _logger;
    private readonly IReadOnlyList<IMigrationHook<TContext>> _hooks;
    private readonly IDatabaseBackupProvider? _backupProvider;
    private readonly string _environmentName;

    /// <summary>Yeni bir runner oluşturur; bağımlılıklar DI tarafından sağlanır.</summary>
    public MigrationRunner(
        TContext context,
        IOptionsMonitor<SmartMigratorOptions> options,
        ILogger<MigrationRunner<TContext>> logger,
        IEnumerable<IMigrationHook<TContext>> hooks,
        IHostEnvironment? environment = null,
        IDatabaseBackupProvider? backupProvider = null)
    {
        _context = context;
        _options = options.Get(SmartMigratorNames.OptionsName<TContext>());
        _logger = logger;
        _hooks = hooks.ToList();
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
        var db = _context.Database;
        var applied = (await db.GetAppliedMigrationsAsync(ct)).ToList();
        var pending = (await db.GetPendingMigrationsAsync(ct)).ToList();
        return new MigrationReport(applied, pending, [], null, TimeSpan.Zero, true, null);
    }

    /// <inheritdoc />
    public Task<MigrationReport> RunAsync(CancellationToken ct = default) =>
        throw new NotImplementedException("Faz 3'te uygulanacak.");
}
