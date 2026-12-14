using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartMigrator.Abstractions;
using SmartMigrator.SqlServer;

// Kullanıcı ek "using" yazmadan .UseSqlServerBackup() kullanabilsin diye standart DI namespace'i kullanılır.
namespace Microsoft.Extensions.DependencyInjection;

/// <summary>SmartMigrator için SQL Server uzantıları.</summary>
public static class SmartMigratorSqlServerBuilderExtensions
{
    /// <summary>
    /// Migration öncesi yedek için SQL Server yedek sağlayıcısını (<c>BACKUP DATABASE ... WITH INIT</c>) kullanır.
    /// Yedeğin alınması için ayrıca <c>BackupBeforeMigrate: true</c> ve <c>BackupFolder</c> ayarlanmalıdır.
    /// </summary>
    public static ISmartMigratorBuilder UseSqlServerBackup(
        this ISmartMigratorBuilder builder,
        Action<SqlServerBackupOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var options = builder.Services.AddOptions<SqlServerBackupOptions>();
        if (configure is not null)
            options.Configure(configure);

        builder.Services.Replace(ServiceDescriptor.Singleton<IDatabaseBackupProvider, SqlServerBackupProvider>());
        return builder;
    }
}
