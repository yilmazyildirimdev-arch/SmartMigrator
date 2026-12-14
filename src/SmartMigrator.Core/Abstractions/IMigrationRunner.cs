using Microsoft.EntityFrameworkCore;
using SmartMigrator.Models;

namespace SmartMigrator.Abstractions;

/// <summary>Belirli bir DbContext için migration durumunu sorgular ve migration'ları uygular.</summary>
public interface IMigrationRunner<TContext> where TContext : DbContext
{
    /// <summary>Uygulanmış ve bekleyen migration'ları raporlar; veritabanını değiştirmez.</summary>
    Task<MigrationReport> GetStatusAsync(CancellationToken ct = default);

    /// <summary>Ayarlara göre (ortam koruması, yedek, hook'lar) bekleyen migration'ları uygular.</summary>
    Task<MigrationReport> RunAsync(CancellationToken ct = default);
}
