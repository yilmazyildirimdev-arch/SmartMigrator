using Microsoft.EntityFrameworkCore;

namespace SmartMigrator.Abstractions;

/// <summary>
/// Veritabanı sağlayıcısına özel yedekleme. SQL Server, PostgreSQL vb. için ayrı paketlerde uygulanır.
/// </summary>
public interface IDatabaseBackupProvider
{
    /// <summary>Bu sağlayıcının verilen context'in veritabanını yedekleyip yedekleyemeyeceği.</summary>
    bool CanBackup(DbContext context) => true;

    /// <summary>Veritabanının yedeğini alır ve oluşan yedek dosyasının tam yolunu döner.</summary>
    Task<string> BackupAsync(DbContext context, string folder, CancellationToken ct = default);
}
