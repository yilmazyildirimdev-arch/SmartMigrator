namespace SmartMigrator.Models;

/// <summary>Yıkıcı değişikliğin türü.</summary>
public enum DestructiveChangeKind
{
    /// <summary>Tablo siliniyor (DropTable).</summary>
    DropTable,
    /// <summary>Kolon siliniyor (DropColumn).</summary>
    DropColumn,
    /// <summary>Şema siliniyor (DropSchema).</summary>
    DropSchema,
    /// <summary>Sequence siliniyor (DropSequence); mevcut sayaç değeri kaybolur.</summary>
    DropSequence,
    /// <summary>Seed verisi siliniyor (DeleteData).</summary>
    DeleteData,
    /// <summary>Kolon tipi değişiyor ya da kısaltılıyor; veri kesilebilir veya dönüşüm hata verebilir.</summary>
    AlterColumnType,
    /// <summary>NULL kabul eden kolon zorunlu yapılıyor; mevcut NULL'lar varsayılanla değişir ya da işlem hata verir.</summary>
    AlterColumnNullability,
    /// <summary>Elle yazılmış SQL yıkıcı bir komut (DROP, DELETE, TRUNCATE) içeriyor.</summary>
    RawSql,
}

/// <summary>Bekleyen bir migration'da tespit edilen yıkıcı (veri kaybettirebilecek) değişiklik.</summary>
/// <param name="MigrationId">Değişikliğin bulunduğu migration.</param>
/// <param name="Kind">Değişikliğin türü.</param>
/// <param name="Table">Etkilenen tablo (şemasıyla); yoksa null.</param>
/// <param name="Column">Etkilenen kolon; yoksa null.</param>
/// <param name="Description">İnsan tarafından okunabilir açıklama.</param>
public sealed record DestructiveChange(
    string MigrationId,
    DestructiveChangeKind Kind,
    string? Table,
    string? Column,
    string Description)
{
    /// <inheritdoc />
    public override string ToString() => $"{MigrationId}: {Description}";
}
