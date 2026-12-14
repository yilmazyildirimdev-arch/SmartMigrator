using Microsoft.EntityFrameworkCore;
using SmartMigrator.Models;

namespace SmartMigrator.Abstractions;

/// <summary>
/// Migration çalıştırmalarının genişletilmiş geçmişini (kim, nerede, ne kadar sürdü, yedek, hata...)
/// kullanıcının DbContext modelinden BAĞIMSIZ bir tabloda saklar. Sağlayıcıya özel paketlerde uygulanır
/// (ör. <c>.UseSqlServerHistory()</c>).
/// </summary>
/// <remarks>
/// <c>tableName</c> parametreleri <c>Tablo</c> ya da <c>Sema.Tablo</c> biçimindedir ve
/// ayarlarda doğrulanmıştır; yine de uygulamalar adı kaçışlayarak (ör. köşeli parantez) kullanmalıdır.
/// </remarks>
public interface IMigrationHistoryStore
{
    /// <summary>Bu store'un verilen context'in veritabanına yazıp yazamayacağı.</summary>
    bool CanStore(DbContext context) => true;

    /// <summary>Geçmiş tablosu yoksa oluşturur (idempotent).</summary>
    Task EnsureCreatedAsync(DbContext context, string tableName, CancellationToken ct = default);

    /// <summary>Yeni bir geçmiş kaydı ekler. Tablo yoksa önce oluşturur.</summary>
    Task AddAsync(DbContext context, string tableName, MigrationHistoryEntry entry, CancellationToken ct = default);

    /// <summary>En yeni kayıtları (yeniden eskiye) döner. Tablo yoksa boş liste döner ve tablo OLUŞTURMAZ.</summary>
    Task<IReadOnlyList<MigrationHistoryEntry>> GetRecentAsync(DbContext context, string tableName, int count, CancellationToken ct = default);
}
