using Microsoft.EntityFrameworkCore;
using SmartMigrator.Models;

namespace SmartMigrator.Abstractions;

/// <summary>
/// Tipten bağımsız runner. Birden çok DbContext'i aynı yerden (ör. durum endpoint'i) yönetmek için kullanılır.
/// </summary>
public interface IMigrationRunner
{
    /// <summary>Runner'ın çalıştığı DbContext tipi.</summary>
    Type ContextType { get; }

    /// <summary>Uygulanmış ve bekleyen migration'ları raporlar; veritabanını değiştirmez.</summary>
    Task<MigrationReport> GetStatusAsync(CancellationToken ct = default);

    /// <summary>Ayarlara göre (ortam koruması, yedek, hook'lar) bekleyen migration'ları uygular.</summary>
    Task<MigrationReport> RunAsync(CancellationToken ct = default);

    /// <summary>
    /// Ayarlardan (AutoMigrate, ortam koruması, DryRun) BAĞIMSIZ önizleme: bekleyen migration'ları, yıkıcı değişiklik
    /// uyarılarını ve çalıştırılacak SQL'i döner. Veritabanını değiştirmez, yedek almaz, hook çalıştırmaz.
    /// </summary>
    Task<MigrationReport> PreviewAsync(CancellationToken ct = default);

    /// <summary>
    /// Genişletilmiş geçmiş tablosundaki en yeni kayıtları döner. Geçmiş store'u kayıtlı değilse
    /// ya da tablo/veritabanı henüz yoksa boş liste döner.
    /// </summary>
    Task<IReadOnlyList<MigrationHistoryEntry>> GetHistoryAsync(int count = 20, CancellationToken ct = default);
}

/// <summary>Belirli bir DbContext için migration durumunu sorgular ve migration'ları uygular.</summary>
public interface IMigrationRunner<TContext> : IMigrationRunner where TContext : DbContext
{
    /// <inheritdoc cref="IMigrationRunner.GetStatusAsync"/>
    new Task<MigrationReport> GetStatusAsync(CancellationToken ct = default);

    /// <inheritdoc cref="IMigrationRunner.RunAsync"/>
    new Task<MigrationReport> RunAsync(CancellationToken ct = default);

    Type IMigrationRunner.ContextType => typeof(TContext);
    Task<MigrationReport> IMigrationRunner.GetStatusAsync(CancellationToken ct) => GetStatusAsync(ct);
    Task<MigrationReport> IMigrationRunner.RunAsync(CancellationToken ct) => RunAsync(ct);
}
