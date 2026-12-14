namespace SmartMigrator.SqlServer;

/// <summary>SQL Server tanımlayıcı ve metin kaçışlama yardımcıları (T-SQL QUOTENAME mantığı).</summary>
internal static class SqlIdentifier
{
    /// <summary><c>QUOTENAME(ad)</c> ile aynı: köşeli parantez içine alır, içerideki <c>]</c> karakterini <c>]]</c> yapar.</summary>
    public static string Quote(string name) => "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";

    /// <summary><c>Sema.Tablo</c> → <c>[Sema].[Tablo]</c>; <c>Tablo</c> → <c>[Tablo]</c>.</summary>
    public static string QuoteMultipart(string name) =>
        string.Join('.', name.Split('.').Select(Quote));

    /// <summary>Son parça (şemasız tablo adı).</summary>
    public static string LastPart(string name) => name.Split('.')[^1];

    /// <summary>N'...' metin sabiti: tek tırnakları ikiler.</summary>
    public static string Literal(string value) => "N'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}
