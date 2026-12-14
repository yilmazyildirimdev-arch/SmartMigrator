using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmartMigrator.Abstractions;
using SmartMigrator.DependencyInjection;
using SmartMigrator.Models;
using SmartMigrator.Options;
using SmartMigrator.Services;

namespace SmartMigrator.Tests;

public class DependencyInjectionTests
{
    private sealed class TestContext(DbContextOptions<TestContext> o) : DbContext(o);

    private sealed class NoopHook : IMigrationHook<TestContext>
    {
        public Task OnBeforeMigrateAsync(TestContext c, IReadOnlyList<string> p, CancellationToken ct) => Task.CompletedTask;
        public Task OnAfterMigrateAsync(TestContext c, MigrationReport r, CancellationToken ct) => Task.CompletedTask;
    }

    private static IConfiguration Config(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static ServiceProvider Build(IConfiguration config, Action<ISmartMigratorBuilder>? extra = null)
    {
        var services = new ServiceCollection();
        // Bağlantı kurulmaz; yalnızca DI çözümlemesi test edilir.
        services.AddDbContext<TestContext>(o => o.UseSqlServer("Server=.;Database=Yok;Trusted_Connection=True"));
        var builder = services.AddSmartMigrator<TestContext>(config);
        extra?.Invoke(builder);
        return services.BuildServiceProvider(validateScopes: true);
    }

    [Fact]
    public void Binds_options_from_configuration()
    {
        using var sp = Build(Config(new()
        {
            ["SmartMigrator:AutoMigrate"] = "false",
            ["SmartMigrator:BackupBeforeMigrate"] = "true",
            ["SmartMigrator:BackupFolder"] = @"C:\SqlYedekler",
            ["SmartMigrator:AllowedEnvironments:0"] = "Development",
            ["SmartMigrator:AllowedEnvironments:1"] = "Staging",
            ["SmartMigrator:FailOnError"] = "false",
            ["SmartMigrator:CommandTimeoutSeconds"] = "120",
        }));

        var o = sp.GetRequiredService<IOptionsMonitor<SmartMigratorOptions>>()
                  .Get(SmartMigratorNames.OptionsName<TestContext>());

        Assert.False(o.AutoMigrate);
        Assert.True(o.BackupBeforeMigrate);
        Assert.Equal(@"C:\SqlYedekler", o.BackupFolder);
        Assert.Equal(["Development", "Staging"], o.AllowedEnvironments); // varsayılanla birleşmemeli
        Assert.False(o.FailOnError);
        Assert.Equal(120, o.CommandTimeoutSeconds);
        Assert.True(o.IsEnvironmentAllowed("staging"));
        Assert.False(o.IsEnvironmentAllowed("Production"));
    }

    [Fact]
    public void Uses_defaults_when_section_missing()
    {
        using var sp = Build(Config([]));
        var o = sp.GetRequiredService<IOptionsMonitor<SmartMigratorOptions>>()
                  .Get(SmartMigratorNames.OptionsName<TestContext>());

        Assert.True(o.AutoMigrate);
        Assert.False(o.BackupBeforeMigrate);
        Assert.Equal(["Development"], o.AllowedEnvironments);
        Assert.True(o.FailOnError);
        Assert.Equal(300, o.CommandTimeoutSeconds);
    }

    [Fact]
    public void Resolves_runner_and_hooks()
    {
        using var sp = Build(Config([]), b => b.AddHook<NoopHook>());
        using var scope = sp.CreateScope();

        var runner = scope.ServiceProvider.GetRequiredService<IMigrationRunner<TestContext>>();
        Assert.IsType<MigrationRunner<TestContext>>(runner);
        Assert.Single(scope.ServiceProvider.GetServices<IMigrationHook<TestContext>>());
    }

    [Fact]
    public void Invalid_options_fail_validation()
    {
        using var sp = Build(Config(new()
        {
            ["SmartMigrator:BackupBeforeMigrate"] = "true",
            ["SmartMigrator:CommandTimeoutSeconds"] = "0",
        }));

        var ex = Assert.Throws<OptionsValidationException>(() =>
            sp.GetRequiredService<IOptionsMonitor<SmartMigratorOptions>>().Get(SmartMigratorNames.OptionsName<TestContext>()));
        Assert.Equal(2, ex.Failures.Count());
    }

    [Fact]
    public void AddHook_rejects_wrong_type()
    {
        Assert.Throws<ArgumentException>(() => Build(Config([]), b => b.AddHook<string>()));
    }
}
