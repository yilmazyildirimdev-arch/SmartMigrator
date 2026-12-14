namespace SmartMigrator.Models;

/// <summary>Bir migration çalıştırmasının raporu ve bitiş zamanı.</summary>
public sealed record MigrationRunRecord(MigrationReport Report, DateTimeOffset FinishedAt);
