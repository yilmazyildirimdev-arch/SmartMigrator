using Microsoft.Extensions.Options;

namespace SmartMigrator.Options;

/// <summary>Ayarların tutarlılığını uygulama açılışında doğrular.</summary>
internal sealed class SmartMigratorOptionsValidator : IValidateOptions<SmartMigratorOptions>
{
    public ValidateOptionsResult Validate(string? name, SmartMigratorOptions options)
    {
        var errors = new List<string>();

        if (options.CommandTimeoutSeconds <= 0)
            errors.Add($"{nameof(SmartMigratorOptions.CommandTimeoutSeconds)} sıfırdan büyük olmalıdır.");

        if (options.BackupBeforeMigrate && string.IsNullOrWhiteSpace(options.BackupFolder))
            errors.Add($"{nameof(SmartMigratorOptions.BackupBeforeMigrate)} açıkken {nameof(SmartMigratorOptions.BackupFolder)} boş olamaz.");

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
