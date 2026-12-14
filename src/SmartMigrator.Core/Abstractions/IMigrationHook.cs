using Microsoft.EntityFrameworkCore;
using SmartMigrator.Models;

namespace SmartMigrator.Abstractions;

/// <summary>Migration öncesi ve sonrası özel işlemler (seed, önbellek temizleme vb.) için kanca.</summary>
/// <remarks>
/// Hook'lar DI kapsamından (scoped) çözülür; yapıcıda istediğiniz servisi (ILogger, IConfiguration vb.) alabilirsiniz.
/// <see cref="OnAfterMigrateAsync"/> yalnızca bu çalıştırmada en az bir migration uygulandığında çağrılır;
/// veritabanı zaten güncelse ya da migration atlandıysa (AutoMigrate kapalı, ortam izinli değil) hiçbir hook çalışmaz.
/// </remarks>
public interface IMigrationHook<TContext> where TContext : DbContext
{
    /// <summary>
    /// Çalışma sırası; küçük değer önce çalışır (varsayılan 0). Eşit değerlerde kayıt sırası korunur.
    /// </summary>
    int Order => 0;

    /// <summary>Bekleyen migration'lar uygulanmadan hemen önce çağrılır.</summary>
    Task OnBeforeMigrateAsync(TContext context, IReadOnlyList<string> pending, CancellationToken ct);

    /// <summary>Migration'lar başarıyla uygulandıktan sonra çağrılır.</summary>
    Task OnAfterMigrateAsync(TContext context, MigrationReport report, CancellationToken ct);
}
