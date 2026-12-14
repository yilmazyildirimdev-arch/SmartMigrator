namespace SmartMigrator.Options;

/// <summary>
/// SmartMigrator davranış ayarları. appsettings.json içindeki "SmartMigrator" bölümünden okunur.
/// </summary>
public sealed class SmartMigratorOptions
{
    /// <summary>Varsayılan yapılandırma bölümü adı.</summary>
    public const string SectionName = "SmartMigrator";

    /// <summary>Uygulama açılışında bekleyen migration'lar otomatik uygulansın mı?</summary>
    public bool AutoMigrate { get; set; } = true;

    /// <summary>Migration öncesinde veritabanı yedeği alınsın mı?</summary>
    public bool BackupBeforeMigrate { get; set; }

    /// <summary>
    /// Yedek dosyalarının yazılacağı klasör. SQL Server'da bu yol
    /// veritabanı sunucusunun bakış açısından geçerli olmalıdır.
    /// </summary>
    public string? BackupFolder { get; set; }

    /// <summary>
    /// Otomatik migration'a izin verilen ortamlar (büyük/küçük harf duyarsız).
    /// Boş bırakılırsa hiçbir ortamda otomatik migration çalışmaz.
    /// </summary>
    public string[] AllowedEnvironments { get; set; } = ["Development"];

    /// <summary>Hata olduğunda istisna fırlatılsın mı (true) yoksa yalnızca raporlansın mı (false)?</summary>
    public bool FailOnError { get; set; } = true;

    /// <summary>Migration komutları için zaman aşımı (saniye).</summary>
    public int CommandTimeoutSeconds { get; set; } = 300;

    /// <summary>
    /// Dry-run modu: açıkken bekleyen migration'lar ve yıkıcı değişiklik uyarıları hesaplanır, çalıştırılacak SQL
    /// üretilip loglanır; ancak migration UYGULANMAZ, yedek alınmaz, hook'lar çalışmaz ve geçmişe kayıt yazılmaz.
    /// AutoMigrate ve ortam koruması yine geçerlidir.
    /// </summary>
    public bool DryRun { get; set; }

    /// <summary>
    /// Genişletilmiş geçmiş tablosunun adı (<c>Tablo</c> ya da <c>Sema.Tablo</c>). Yalnızca bir geçmiş
    /// store'u kayıtlıysa (ör. <c>.UseSqlServerHistory()</c>) kullanılır. Şema önceden var olmalıdır.
    /// </summary>
    public string HistoryTableName { get; set; } = "__SmartMigratorHistory";

    /// <summary>Verilen ortam adının izinli ortamlar arasında olup olmadığını döner.</summary>
    public bool IsEnvironmentAllowed(string environmentName) =>
        AllowedEnvironments.Any(e => string.Equals(e?.Trim(), environmentName, StringComparison.OrdinalIgnoreCase));
}
