namespace SmartMigrator.Models;

/// <summary>Geçmiş tablosundaki (varsayılan <c>__SmartMigratorHistory</c>) bir çalıştırma kaydı.</summary>
/// <param name="Id">Kayıt kimliği (yeni kayıtlarda 0; veritabanı atar).</param>
/// <param name="MigrationIds">Bu çalıştırmada uygulanan migration'lar.</param>
/// <param name="AppliedAtUtc">Çalıştırmanın bittiği an (UTC).</param>
/// <param name="AppliedBy">Uygulamayı çalıştıran işletim sistemi kullanıcısı.</param>
/// <param name="MachineName">Makine adı.</param>
/// <param name="EnvironmentName">Ortam (Development, Staging...).</param>
/// <param name="DurationMs">Süre (ms).</param>
/// <param name="BackupPath">Alınan yedeğin yolu; yoksa null.</param>
/// <param name="Success">Başarılı mı?</param>
/// <param name="Error">Hata mesajı; başarılıysa null.</param>
/// <param name="LibraryVersion">SmartMigrator sürümü.</param>
/// <param name="RestoreCommand">Yedeğe geri dönmek için elle çalıştırılacak komut; yedek yoksa null.</param>
public sealed record MigrationHistoryEntry(
    int Id,
    IReadOnlyList<string> MigrationIds,
    DateTime AppliedAtUtc,
    string AppliedBy,
    string MachineName,
    string EnvironmentName,
    long DurationMs,
    string? BackupPath,
    bool Success,
    string? Error,
    string LibraryVersion,
    string? RestoreCommand = null);
