using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using SmartMigrator.Abstractions;
using SmartMigrator.Models;

namespace SmartMigrator.Services;

/// <summary>
/// Varsayılan yıkıcı değişiklik dedektörü. Migration sınıflarından <c>UpOperations</c> listesini
/// üretip veri kaybına yol açabilecek işlemleri işaretler. Sağlayıcıdan bağımsızdır.
/// </summary>
public sealed partial class DestructiveChangeDetector : IDestructiveChangeDetector
{
    /// <inheritdoc />
    public IReadOnlyList<DestructiveChange> Detect(DbContext context, IEnumerable<string> migrationIds)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(migrationIds);

        var assembly = context.GetService<IMigrationsAssembly>();
        var provider = context.Database.ProviderName
            ?? throw new InvalidOperationException("DbContext için bir veritabanı sağlayıcısı yapılandırılmamış.");

        var result = new List<DestructiveChange>();
        foreach (var id in migrationIds)
        {
            if (!assembly.Migrations.TryGetValue(id, out var type))
                continue; // Assembly'de olmayan migration (ör. veritabanında olup kodda olmayan) incelenemez.

            var migration = assembly.CreateMigration(type, provider);
            foreach (var op in migration.UpOperations)
                Inspect(id, op, result);
        }
        return result;
    }

    private static void Inspect(string id, MigrationOperation op, List<DestructiveChange> result)
    {
        switch (op)
        {
            case DropTableOperation t:
                Add(DestructiveChangeKind.DropTable, Table(t.Schema, t.Name), null,
                    $"{Table(t.Schema, t.Name)} tablosu ve içindeki TÜM VERİ silinecek (DropTable).");
                break;

            case DropColumnOperation c:
                Add(DestructiveChangeKind.DropColumn, Table(c.Schema, c.Table), c.Name,
                    $"{Table(c.Schema, c.Table)}.{c.Name} kolonu ve verisi silinecek (DropColumn).");
                break;

            case DropSchemaOperation s:
                Add(DestructiveChangeKind.DropSchema, null, null, $"{s.Name} şeması silinecek (DropSchema).");
                break;

            case DropSequenceOperation q:
                Add(DestructiveChangeKind.DropSequence, null, null,
                    $"{Table(q.Schema, q.Name)} sequence'i silinecek; mevcut sayaç değeri kaybolur (DropSequence).");
                break;

            case DeleteDataOperation d:
                Add(DestructiveChangeKind.DeleteData, Table(d.Schema, d.Table), null,
                    $"{Table(d.Schema, d.Table)} tablosundan {d.KeyValues.GetLength(0)} seed satırı silinecek (DeleteData).");
                break;

            case AlterColumnOperation a:
                InspectAlterColumn(id, a, result);
                break;

            case SqlOperation sql when DestructiveSql().Match(sql.Sql) is { Success: true } m:
                Add(DestructiveChangeKind.RawSql, null, null,
                    $"Elle yazılmış SQL '{m.Value.ToUpperInvariant()}' komutu içeriyor: {Shorten(sql.Sql)}");
                break;
        }

        void Add(DestructiveChangeKind kind, string? table, string? column, string description) =>
            result.Add(new DestructiveChange(id, kind, table, column, description));
    }

    private static void InspectAlterColumn(string id, AlterColumnOperation a, List<DestructiveChange> result)
    {
        var table = Table(a.Schema, a.Table);
        var old = a.OldColumn;

        var typeChanged =
            old.ClrType != a.ClrType ||
            (old.ColumnType is not null && a.ColumnType is not null &&
             !string.Equals(old.ColumnType, a.ColumnType, StringComparison.OrdinalIgnoreCase) && !IsWidening(old, a));

        if (typeChanged || IsNarrowing(old, a))
        {
            result.Add(new DestructiveChange(id, DestructiveChangeKind.AlterColumnType, table, a.Name,
                $"{table}.{a.Name} kolonu '{Describe(old)}' → '{Describe(a)}' olarak değişiyor; veri kesilebilir veya dönüşüm hata verebilir (AlterColumn)."));
        }

        if (old.IsNullable && !a.IsNullable)
        {
            var effect = a.DefaultValue is not null || a.DefaultValueSql is not null
                ? "mevcut NULL değerler varsayılan değerle değiştirilecek"
                : "mevcut NULL değerler varsa işlem hata verecek";
            result.Add(new DestructiveChange(id, DestructiveChangeKind.AlterColumnNullability, table, a.Name,
                $"{table}.{a.Name} kolonu NULL kabul etmeyecek; {effect} (AlterColumn)."));
        }
    }

    /// <summary>Aynı tipte uzunluk/hassasiyet azalıyor mu? (ör. nvarchar(max) → nvarchar(20))</summary>
    private static bool IsNarrowing(ColumnOperation old, ColumnOperation now) =>
        Less(now.MaxLength, old.MaxLength) || Less(now.Precision, old.Precision) || Less(now.Scale, old.Scale);

    /// <summary>Aynı tipte uzunluk artıyor mu? (ör. nvarchar(20) → nvarchar(50)); bu güvenlidir.</summary>
    private static bool IsWidening(ColumnOperation old, ColumnOperation now) =>
        old.ClrType == now.ClrType && BaseType(old.ColumnType) == BaseType(now.ColumnType) && !IsNarrowing(old, now)
        && !(old.ColumnType!.Contains("max", StringComparison.OrdinalIgnoreCase)
             && !now.ColumnType!.Contains("max", StringComparison.OrdinalIgnoreCase));

    // null = sınırsız (max). "now" sınırlı ve "old" sınırsız ya da daha büyükse daralma vardır.
    private static bool Less(int? now, int? old) => now is not null && (old is null || now < old);

    private static string? BaseType(string? columnType) =>
        columnType is null ? null : columnType.Split('(')[0].Trim().ToLowerInvariant();

    private static string Describe(ColumnOperation c) =>
        c.ColumnType ?? (c.MaxLength is { } len ? $"{c.ClrType.Name}({len})" : c.ClrType.Name);

    private static string Table(string? schema, string name) => schema is null ? name : $"{schema}.{name}";

    private static string Shorten(string sql)
    {
        var oneLine = WhiteSpace().Replace(sql, " ").Trim();
        return oneLine.Length <= 120 ? oneLine : oneLine[..117] + "...";
    }

    [GeneratedRegex(@"\b(DROP\s+(TABLE|COLUMN|SCHEMA|DATABASE|VIEW|PROCEDURE|FUNCTION|INDEX|CONSTRAINT)|TRUNCATE\s+TABLE|DELETE\s+(FROM\s+)?[\[\w""`]|ALTER\s+TABLE\s+\S+\s+DROP)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DestructiveSql();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();
}
