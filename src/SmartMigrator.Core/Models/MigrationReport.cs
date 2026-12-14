namespace SmartMigrator.Models;

/// <summary>Bir migration sorgusunun veya çalıştırmasının sonucu.</summary>
/// <param name="Applied">Veritabanına uygulanmış tüm migration'lar (bu çalıştırmada uygulananlar dahil).</param>
/// <param name="Pending">Henüz uygulanmamış migration'lar.</param>
/// <param name="DestructiveWarnings">Bekleyen migration'larda tespit edilen yıkıcı değişiklik uyarıları.</param>
/// <param name="BackupPath">Alınan yedeğin yolu; yedek alınmadıysa null.</param>
/// <param name="Duration">İşlemin süresi.</param>
/// <param name="Success">İşlem hatasız tamamlandı mı?</param>
/// <param name="Error">Hata mesajı; başarılıysa null.</param>
public sealed record MigrationReport(
    IReadOnlyList<string> Applied,
    IReadOnlyList<string> Pending,
    IReadOnlyList<string> DestructiveWarnings,
    string? BackupPath,
    TimeSpan Duration,
    bool Success,
    string? Error)
{
    /// <summary>Bu çalıştırmada uygulanan migration'lar.</summary>
    public IReadOnlyList<string> AppliedThisRun { get; init; } = [];

    /// <summary>Migration atlandıysa nedeni (ör. AutoMigrate kapalı, ortam izinli değil); aksi halde null.</summary>
    public string? SkippedReason { get; init; }

    /// <summary>
    /// Rapor bir dry-run (<c>DryRun</c> ayarı) ya da önizleme (<c>PreviewAsync</c>) sonucu mu?
    /// true ise veritabanında HİÇBİR değişiklik yapılmamıştır.
    /// </summary>
    public bool IsDryRun { get; init; }

    /// <summary>
    /// Dry-run/önizlemede bekleyen migration'ların çalıştıracağı SQL (son uygulanan migration'dan hedefe kadar);
    /// bekleyen migration yoksa ya da gerçek çalıştırmada null.
    /// </summary>
    public string? GeneratedSql { get; init; }

    /// <summary>
    /// Yedek alındıysa, o yedeğe geri dönmek için ELLE çalıştırılacak komut (ör. SSMS'te). Otomatik çalıştırılmaz.
    /// </summary>
    public string? RestoreCommand { get; init; }

    /// <summary>Bekleyen migration var mı?</summary>
    public bool HasPending => Pending.Count > 0;

    /// <summary>Boş, başarılı bir rapor.</summary>
    public static MigrationReport Empty { get; } = new([], [], [], null, TimeSpan.Zero, true, null);
}
