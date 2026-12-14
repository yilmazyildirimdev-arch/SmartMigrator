using SmartMigrator.Models;

namespace SmartMigrator.Exceptions;

/// <summary>
/// <see cref="Options.SmartMigratorOptions.FailOnError"/> açıkken migration başarısız olduğunda fırlatılır.
/// Hatanın ayrıntıları <see cref="Report"/> içinde de bulunur.
/// </summary>
public sealed class MigrationFailedException(MigrationReport report, Exception inner)
    : Exception($"Migration başarısız oldu: {inner.Message}", inner)
{
    /// <summary>Hatanın oluştuğu andaki rapor.</summary>
    public MigrationReport Report { get; } = report;
}
