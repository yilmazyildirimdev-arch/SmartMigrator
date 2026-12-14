using Microsoft.EntityFrameworkCore;
using SmartMigrator.Models;

namespace SmartMigrator.Abstractions;

/// <summary>Bekleyen migration'lardaki yıkıcı değişiklikleri (DropColumn, DropTable vb.) tespit eder.</summary>
public interface IDestructiveChangeDetector
{
    /// <summary>
    /// Verilen migration'ların <c>Up</c> işlemlerini inceler. Veritabanına bağlanmaz;
    /// migration'lar derlenmiş assembly'den okunur.
    /// </summary>
    IReadOnlyList<DestructiveChange> Detect(DbContext context, IEnumerable<string> migrationIds);
}
