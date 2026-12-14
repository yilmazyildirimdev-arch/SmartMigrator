using Microsoft.EntityFrameworkCore;
using SmartMigrator.Models;

namespace SmartMigrator.Abstractions;

/// <summary>Migration öncesi ve sonrası özel işlemler (seed, önbellek temizleme vb.) için kanca.</summary>
public interface IMigrationHook<TContext> where TContext : DbContext
{
    /// <summary>Bekleyen migration'lar uygulanmadan hemen önce çağrılır.</summary>
    Task OnBeforeMigrateAsync(TContext context, IReadOnlyList<string> pending, CancellationToken ct);

    /// <summary>Migration'lar başarıyla uygulandıktan sonra çağrılır.</summary>
    Task OnAfterMigrateAsync(TContext context, MigrationReport report, CancellationToken ct);
}
