using SmartMigrator.Models;

namespace SmartMigrator.AspNetCore;

/// <summary>Migration durum endpoint'inin JSON yanıtı.</summary>
/// <param name="Environment">Uygulamanın çalıştığı ortam.</param>
/// <param name="CheckedAt">Durumun okunduğu an (UTC).</param>
/// <param name="Contexts">Her DbContext için durum.</param>
public sealed record MigrationStatusResponse(string Environment, DateTimeOffset CheckedAt, IReadOnlyList<ContextMigrationStatus> Contexts);

/// <summary>
/// Tek bir DbContext'in güncel durumu, son çalıştırması ve genişletilmiş geçmişi
/// (yalnızca <c>.UseSqlServerHistory()</c> gibi bir geçmiş store'u kayıtlıysa dolu; en yeni 20 kayıt).
/// </summary>
public sealed record ContextMigrationStatus(
    string Context,
    bool Success,
    string? Error,
    bool HasPending,
    IReadOnlyList<string> Applied,
    IReadOnlyList<string> Pending,
    LastRunInfo? LastRun,
    IReadOnlyList<MigrationHistoryEntry> History);

/// <summary>Uygulama açılışındaki (son) migration çalıştırmasının özeti.</summary>
public sealed record LastRunInfo(
    DateTimeOffset FinishedAt,
    bool Success,
    string? Error,
    string? SkippedReason,
    IReadOnlyList<string> AppliedThisRun,
    IReadOnlyList<string> DestructiveWarnings,
    string? BackupPath,
    double DurationMs)
{
    internal static LastRunInfo From(MigrationRunRecord r) => new(
        r.FinishedAt, r.Report.Success, r.Report.Error, r.Report.SkippedReason, r.Report.AppliedThisRun,
        r.Report.DestructiveWarnings, r.Report.BackupPath, Math.Round(r.Report.Duration.TotalMilliseconds, 1));
}
