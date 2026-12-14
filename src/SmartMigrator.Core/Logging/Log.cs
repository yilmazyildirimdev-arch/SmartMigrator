using Microsoft.Extensions.Logging;

namespace SmartMigrator.Logging;

/// <summary>Yüksek performanslı (kaynak üreteçli) log mesajları. Olay kimlikleri 1000-1099 aralığındadır.</summary>
internal static partial class Log
{
    [LoggerMessage(1000, LogLevel.Information, "[{Context}] Migration kontrolü başlıyor (ortam: {Environment}).")]
    public static partial void Starting(ILogger logger, string context, string environment);

    [LoggerMessage(1001, LogLevel.Information, "[{Context}] AutoMigrate kapalı; migration atlandı.")]
    public static partial void AutoMigrateDisabled(ILogger logger, string context);

    [LoggerMessage(1002, LogLevel.Warning, "[{Context}] '{Environment}' ortamında otomatik migration'a izin yok (izinli: {Allowed}); migration atlandı.")]
    public static partial void EnvironmentNotAllowed(ILogger logger, string context, string environment, string allowed);

    [LoggerMessage(1003, LogLevel.Information, "[{Context}] Veritabanı güncel; bekleyen migration yok ({AppliedCount} migration uygulanmış).")]
    public static partial void UpToDate(ILogger logger, string context, int appliedCount);

    [LoggerMessage(1004, LogLevel.Information, "[{Context}] {Count} bekleyen migration bulundu: {Pending}")]
    public static partial void PendingFound(ILogger logger, string context, int count, string pending);

    [LoggerMessage(1005, LogLevel.Warning, "[{Context}] YIKICI DEĞİŞİKLİK: {Warning}")]
    public static partial void DestructiveChange(ILogger logger, string context, string warning);

    [LoggerMessage(1006, LogLevel.Information, "[{Context}] Yedek alınıyor: {Folder}")]
    public static partial void BackupStarting(ILogger logger, string context, string folder);

    [LoggerMessage(1007, LogLevel.Information, "[{Context}] Yedek alındı: {Path} ({ElapsedMs} ms)")]
    public static partial void BackupCompleted(ILogger logger, string context, string path, long elapsedMs);

    [LoggerMessage(1008, LogLevel.Information, "[{Context}] Veritabanı henüz yok; yedek atlandı.")]
    public static partial void BackupSkippedNoDatabase(ILogger logger, string context);

    [LoggerMessage(1009, LogLevel.Information, "[{Context}] Hook çalışıyor: {Hook}.{Stage}")]
    public static partial void HookRunning(ILogger logger, string context, string hook, string stage);

    [LoggerMessage(1010, LogLevel.Information, "[{Context}] Migration'lar uygulanıyor (komut zaman aşımı: {TimeoutSeconds} sn)...")]
    public static partial void Migrating(ILogger logger, string context, int timeoutSeconds);

    [LoggerMessage(1011, LogLevel.Information, "[{Context}] {Count} migration {ElapsedMs} ms içinde uygulandı: {Applied}")]
    public static partial void Migrated(ILogger logger, string context, int count, long elapsedMs, string applied);

    [LoggerMessage(1012, LogLevel.Error, "[{Context}] Migration başarısız oldu ({ElapsedMs} ms).")]
    public static partial void Failed(ILogger logger, Exception exception, string context, long elapsedMs);

    [LoggerMessage(1013, LogLevel.Warning, "[{Context}] FailOnError kapalı; hata raporlandı ve uygulama çalışmaya devam ediyor.")]
    public static partial void FailureSuppressed(ILogger logger, string context);

    [LoggerMessage(1014, LogLevel.Warning, "[{Context}] Yıkıcı değişiklik tespiti yapılamadı; migration'a devam ediliyor.")]
    public static partial void DetectionFailed(ILogger logger, Exception exception, string context);

    [LoggerMessage(1015, LogLevel.Warning, "[{Context}] {Count} yıkıcı değişiklik bulundu. Yedeğiniz olduğundan emin olun!")]
    public static partial void DestructiveSummary(ILogger logger, string context, int count);

    [LoggerMessage(1016, LogLevel.Information, "[{Context}] Hook tamamlandı: {Hook}.{Stage} ({ElapsedMs} ms)")]
    public static partial void HookCompleted(ILogger logger, string context, string hook, string stage, long elapsedMs);

    [LoggerMessage(1019, LogLevel.Warning, "[{Context}] DRY-RUN: {Count} bekleyen migration UYGULANMADI (yedek alınmadı, hook'lar çalışmadı). Üretilen SQL {Length} karakter.")]
    public static partial void DryRunCompleted(ILogger logger, string context, int count, int length);

    [LoggerMessage(1020, LogLevel.Information, "[{Context}] DRY-RUN SQL:\n{Sql}")]
    public static partial void DryRunSql(ILogger logger, string context, string sql);

    [LoggerMessage(1021, LogLevel.Debug, "[{Context}] Önizleme: {Count} bekleyen migration, {Warnings} uyarı.")]
    public static partial void Previewed(ILogger logger, string context, int count, int warnings);

    [LoggerMessage(1022, LogLevel.Error, "[{Context}] Migration başarısız oldu ancak öncesinde yedek alındı ({BackupPath}). Geri dönmek için aşağıdaki komutu SQL Server Management Studio'da çalıştırın:\n{RestoreCommand}")]
    public static partial void RestoreHint(ILogger logger, string context, string backupPath, string restoreCommand);

    [LoggerMessage(1017, LogLevel.Debug, "[{Context}] Geçmiş kaydı yazıldı ({Table}, başarılı={Success}).")]
    public static partial void HistoryWritten(ILogger logger, string context, string table, bool success);

    [LoggerMessage(1018, LogLevel.Warning, "[{Context}] Geçmiş kaydı yazılamadı ({Table}); migration sonucu etkilenmedi.")]
    public static partial void HistoryFailed(ILogger logger, Exception exception, string context, string table);
}
