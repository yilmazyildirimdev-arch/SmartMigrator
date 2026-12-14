namespace SmartMigrator.SqlServer;

/// <summary>SQL Server yedekleme ayarları.</summary>
public sealed class SqlServerBackupOptions
{
    /// <summary>
    /// COPY_ONLY yedek alınsın mı? Açıkken (varsayılan) migration öncesi yedeği,
    /// mevcut tam/fark yedek zincirinizi bozmaz.
    /// </summary>
    public bool CopyOnly { get; set; } = true;

    /// <summary>Yedek sıkıştırılsın mı? SQL Server Express/LocalDB sıkıştırmayı desteklemez.</summary>
    public bool Compression { get; set; }

    /// <summary>Yedekten sonra RESTORE VERIFYONLY ile doğrulama yapılsın mı?</summary>
    public bool Verify { get; set; }

    /// <summary>
    /// Klasör yoksa sunucu tarafında oluşturulmaya çalışılsın mı (xp_create_subdir, sysadmin yetkisi gerekir)?
    /// Başarısız olursa yedek alma yine denenir.
    /// </summary>
    public bool CreateFolderIfMissing { get; set; } = true;

    /// <summary>
    /// Dosya adı biçimi. {database} ve {timestamp} (yyyyMMdd_HHmmss_fff, UTC) yer tutucuları kullanılabilir.
    /// </summary>
    public string FileNameFormat { get; set; } = "{database}_{timestamp}_premigration.bak";
}
