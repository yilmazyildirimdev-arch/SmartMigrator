using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace SmartMigrator.Options;

/// <summary>Ayarların tutarlılığını uygulama açılışında doğrular.</summary>
internal sealed partial class SmartMigratorOptionsValidator : IValidateOptions<SmartMigratorOptions>
{
    public ValidateOptionsResult Validate(string? name, SmartMigratorOptions options)
    {
        var errors = new List<string>();

        if (options.CommandTimeoutSeconds <= 0)
            errors.Add($"{nameof(SmartMigratorOptions.CommandTimeoutSeconds)} sıfırdan büyük olmalıdır.");

        if (options.BackupBeforeMigrate && string.IsNullOrWhiteSpace(options.BackupFolder))
            errors.Add($"{nameof(SmartMigratorOptions.BackupBeforeMigrate)} açıkken {nameof(SmartMigratorOptions.BackupFolder)} boş olamaz.");

        if (string.IsNullOrWhiteSpace(options.HistoryTableName) || !TableName().IsMatch(options.HistoryTableName))
            errors.Add($"{nameof(SmartMigratorOptions.HistoryTableName)} geçersiz: '{options.HistoryTableName}'. " +
                       "Harf/rakam/alt çizgi içeren 'Tablo' ya da 'Sema.Tablo' biçiminde olmalıdır (en fazla 128 karakter).");

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    // Güvenli tanımlayıcı: harf/_ ile başlar, harf/rakam/_ içerir; isteğe bağlı tek şema öneki.
    [GeneratedRegex(@"^([A-Za-z_][A-Za-z0-9_]{0,127}\.)?[A-Za-z_][A-Za-z0-9_]{0,127}$")]
    private static partial Regex TableName();
}
