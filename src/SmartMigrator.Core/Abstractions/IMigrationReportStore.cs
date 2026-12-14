using SmartMigrator.Models;

namespace SmartMigrator.Abstractions;

/// <summary>Her DbContext için son migration çalıştırmasının raporunu bellekte saklar.</summary>
public interface IMigrationReportStore
{
    /// <summary>Son çalıştırma raporunu kaydeder.</summary>
    void Save(Type contextType, MigrationReport report);

    /// <summary>Son çalıştırma kaydını döner; henüz çalıştırılmadıysa null.</summary>
    MigrationRunRecord? GetLast(Type contextType);
}
