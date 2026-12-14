using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartMigrator.Abstractions;
using SmartMigrator.Models;

// WebApplication (ve her IHost) üzerinde ek "using" olmadan görünsün diye.
namespace Microsoft.Extensions.Hosting;

/// <summary>Uygulama açılışında migration çalıştırma uzantıları.</summary>
public static class SmartMigratorHostExtensions
{
    /// <summary>
    /// <typeparamref name="TContext"/> için bekleyen migration'ları ayarlara göre uygular.
    /// <c>app.Run()</c> öncesinde çağırın. <c>FailOnError</c> açıkken hata durumunda
    /// <see cref="SmartMigrator.Exceptions.MigrationFailedException"/> fırlatır ve uygulama başlamaz.
    /// </summary>
    public static async Task<MigrationReport> RunMigrationsAsync<TContext>(this IHost app, CancellationToken ct = default)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(app);

        await using var scope = app.Services.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetService<IMigrationRunner<TContext>>()
            ?? throw new InvalidOperationException(
                $"{typeof(TContext).Name} için SmartMigrator kayıtlı değil. " +
                $"builder.Services.AddSmartMigrator<{typeof(TContext).Name}>(builder.Configuration) çağırın.");

        return await runner.RunAsync(ct);
    }
}
