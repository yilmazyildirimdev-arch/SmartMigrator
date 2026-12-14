using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SmartMigrator.Abstractions;

namespace SmartMigrator.AspNetCore.HealthChecks;

/// <summary>
/// Bekleyen migration varsa <c>failureStatus</c> (varsayılan Degraded), veritabanına
/// ulaşılamıyorsa Unhealthy, aksi halde Healthy döner.
/// </summary>
public sealed class PendingMigrationsHealthCheck<TContext>(IServiceScopeFactory scopeFactory) : IHealthCheck
    where TContext : DbContext
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<IMigrationRunner<TContext>>();
        var report = await runner.GetStatusAsync(cancellationToken);

        var data = new Dictionary<string, object>
        {
            ["context"] = typeof(TContext).Name,
            ["applied"] = report.Applied.Count,
            ["pending"] = report.Pending,
        };

        if (!report.Success)
            return new HealthCheckResult(HealthStatus.Unhealthy, $"Migration durumu okunamadı: {report.Error}", data: data);

        if (report.HasPending)
            return new HealthCheckResult(context.Registration.FailureStatus,
                $"{report.Pending.Count} bekleyen migration var: {string.Join(", ", report.Pending)}", data: data);

        return HealthCheckResult.Healthy($"Veritabanı güncel ({report.Applied.Count} migration uygulanmış).", data);
    }
}
