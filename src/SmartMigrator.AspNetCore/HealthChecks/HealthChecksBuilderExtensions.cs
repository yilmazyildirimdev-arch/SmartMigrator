using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SmartMigrator.AspNetCore.HealthChecks;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>SmartMigrator health check uzantıları.</summary>
public static class SmartMigratorHealthChecksBuilderExtensions
{
    /// <summary>
    /// <typeparamref name="TContext"/> için bekleyen migration health check'i ekler.
    /// </summary>
    /// <param name="builder">Health check builder.</param>
    /// <param name="name">Kontrol adı; varsayılan "migrations-{Context}".</param>
    /// <param name="failureStatus">Bekleyen migration varken dönülecek durum; varsayılan Degraded.</param>
    /// <param name="tags">Etiketler (ör. "ready").</param>
    public static IHealthChecksBuilder AddPendingMigrationsCheck<TContext>(
        this IHealthChecksBuilder builder,
        string? name = null,
        HealthStatus failureStatus = HealthStatus.Degraded,
        IEnumerable<string>? tags = null)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.AddCheck<PendingMigrationsHealthCheck<TContext>>(
            name ?? $"migrations-{typeof(TContext).Name}", failureStatus, tags ?? []);
    }
}
