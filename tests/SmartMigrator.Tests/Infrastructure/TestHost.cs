using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartMigrator.Abstractions;
using SmartMigrator.Options;
using SmartMigrator.Tests.TestModel;

namespace SmartMigrator.Tests.Infrastructure;

/// <summary>Runner testleri için küçük DI kabı kurar.</summary>
public static class TestHost
{
    public static ServiceProvider Build(
        string connectionString,
        Action<SmartMigratorOptions>? configure = null,
        string environment = "Development",
        ListLoggerProvider? logs = null,
        Action<ISmartMigratorBuilder>? extra = null) =>
        Build<ShopContext>(connectionString, configure, environment, logs, extra);

    public static ServiceProvider Build<TContext>(
        string connectionString,
        Action<SmartMigratorOptions>? configure = null,
        string environment = "Development",
        ListLoggerProvider? logs = null,
        Action<ISmartMigratorBuilder>? extra = null)
        where TContext : DbContext
    {
        var services = new ServiceCollection();
        services.AddLogging(b =>
        {
            b.SetMinimumLevel(LogLevel.Debug);
            if (logs is not null) b.AddProvider(logs);
        });
        services.AddSingleton<IHostEnvironment>(new FakeHostEnvironment(environment));
        services.AddDbContext<TContext>(o => o.UseSqlServer(connectionString));

        var builder = services
            .AddSmartMigrator<TContext>(new ConfigurationBuilder().Build())
            .Configure(o =>
            {
                o.BackupBeforeMigrate = false;
                configure?.Invoke(o);
            });
        extra?.Invoke(builder);

        return services.BuildServiceProvider(validateScopes: true);
    }

    private sealed class FakeHostEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "SmartMigrator.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
