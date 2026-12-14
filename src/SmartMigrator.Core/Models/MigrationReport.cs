namespace SmartMigrator.Models;

/// <summary>Bir migration sorgusunun veya çalıştırmasının sonucu.</summary>
/// <param name="Applied">Veritabanına uygulanmış migration'lar (bu çalıştırmada uygulananlar dahil).</param>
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
    /// <summary>Bekleyen migration var mı?</summary>
    public bool HasPending => Pending.Count > 0;

    /// <summary>Boş, başarılı bir rapor.</summary>
    public static MigrationReport Empty { get; } = new([], [], [], null, TimeSpan.Zero, true, null);
}
