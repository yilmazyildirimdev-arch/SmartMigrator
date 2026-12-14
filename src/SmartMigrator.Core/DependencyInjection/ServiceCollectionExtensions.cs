using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SmartMigrator.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using SmartMigrator.Abstractions;
using SmartMigrator.Models;
using SmartMigrator.Options;
using SmartMigrator.Services;

// Kullanıcı ek "using" yazmadan AddSmartMigrator() kullanabilsin diye standart DI namespace'i kullanılır.
namespace Microsoft.Extensions.DependencyInjection;

/// <summary>SmartMigrator servis kayıt uzantıları.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// <typeparamref name="TContext"/> için SmartMigrator'ı kaydeder. Ayarlar
    /// <paramref name="configuration"/> içindeki <paramref name="sectionName"/> bölümünden okunur.
    /// <typeparamref name="TContext"/>'in ayrıca <c>AddDbContext</c> ile kayıtlı olması gerekir.
    /// </summary>
    public static ISmartMigratorBuilder AddSmartMigrator<TContext>(
        this IServiceCollection services,
        IConfiguration configuration,
        string sectionName = SmartMigratorOptions.SectionName)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var builder = services.AddSmartMigrator<TContext>(_ => { });
        var section = configuration.GetSection(sectionName);
        services.AddOptions<SmartMigratorOptions>(builder.OptionsName).Configure(o =>
        {
            section.Bind(o);
            // Dizi bağlama mevcut varsayılanların sonuna ekler; listeyi tamamen değiştirmek için ayrıca okunur.
            var envs = section.GetSection(nameof(SmartMigratorOptions.AllowedEnvironments)).Get<string[]>();
            if (envs is not null)
                o.AllowedEnvironments = envs;
        });
        return builder;
    }

    /// <summary>
    /// <typeparamref name="TContext"/> için SmartMigrator'ı kod ile yapılandırarak kaydeder.
    /// </summary>
    public static ISmartMigratorBuilder AddSmartMigrator<TContext>(
        this IServiceCollection services,
        Action<SmartMigratorOptions> configure)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var name = SmartMigratorNames.OptionsName<TContext>();

        services.AddLogging();
        services.AddOptions<SmartMigratorOptions>(name)
            .Configure(configure)
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SmartMigratorOptions>, SmartMigratorOptionsValidator>());
        services.TryAddSingleton<IDestructiveChangeDetector, DestructiveChangeDetector>();
        services.TryAddSingleton<IMigrationReportStore, InMemoryMigrationReportStore>();
        if (!services.Any(d => d.ServiceType == typeof(SmartMigratorContextRegistration)
                               && d.ImplementationInstance is SmartMigratorContextRegistration r
                               && r.ContextType == typeof(TContext)))
            services.AddSingleton(new SmartMigratorContextRegistration(typeof(TContext)));
        services.TryAddScoped<IMigrationRunner<TContext>, MigrationRunner<TContext>>();

        return new SmartMigratorBuilder(services, typeof(TContext), name);
    }

    /// <summary>Ayarları kod ile ek olarak değiştirir (appsettings değerlerinin üzerine yazar).</summary>
    public static ISmartMigratorBuilder Configure(this ISmartMigratorBuilder builder, Action<SmartMigratorOptions> configure)
    {
        builder.Services.Configure(builder.OptionsName, configure);
        return builder;
    }

    /// <summary>Migration öncesi/sonrası çalışacak bir hook ekler.</summary>
    public static ISmartMigratorBuilder AddHook<THook>(this ISmartMigratorBuilder builder)
        where THook : class
    {
        var hookInterface = typeof(IMigrationHook<>).MakeGenericType(builder.ContextType);
        if (!hookInterface.IsAssignableFrom(typeof(THook)))
            throw new ArgumentException($"{typeof(THook).Name}, {hookInterface.Name}<{builder.ContextType.Name}> arayüzünü uygulamalıdır.");

        builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped(hookInterface, typeof(THook)));
        return builder;
    }

    /// <summary>Varsayılan yıkıcı değişiklik dedektörünü özel bir uygulamayla değiştirir.</summary>
    public static ISmartMigratorBuilder UseDestructiveChangeDetector<TDetector>(this ISmartMigratorBuilder builder)
        where TDetector : class, IDestructiveChangeDetector
    {
        builder.Services.Replace(ServiceDescriptor.Singleton<IDestructiveChangeDetector, TDetector>());
        return builder;
    }

    /// <summary>Özel bir geçmiş store'u kullanır (ör. PostgreSQL için kendi uygulamanız).</summary>
    public static ISmartMigratorBuilder UseHistoryStore<TStore>(this ISmartMigratorBuilder builder)
        where TStore : class, IMigrationHistoryStore
    {
        builder.Services.Replace(ServiceDescriptor.Singleton<IMigrationHistoryStore, TStore>());
        return builder;
    }

    /// <summary>Özel bir yedekleme sağlayıcısı kullanır.</summary>
    public static ISmartMigratorBuilder UseBackupProvider<TProvider>(this ISmartMigratorBuilder builder)
        where TProvider : class, IDatabaseBackupProvider
    {
        builder.Services.Replace(ServiceDescriptor.Singleton<IDatabaseBackupProvider, TProvider>());
        return builder;
    }
}
