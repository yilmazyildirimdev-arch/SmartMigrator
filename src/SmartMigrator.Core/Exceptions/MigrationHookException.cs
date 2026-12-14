namespace SmartMigrator.Exceptions;

/// <summary>Bir <see cref="Abstractions.IMigrationHook{TContext}"/> çalışırken oluşan hata.</summary>
public sealed class MigrationHookException(string hookName, string stage, bool migrationsApplied, Exception inner)
    : Exception(BuildMessage(hookName, stage, migrationsApplied, inner), inner)
{
    /// <summary>Hata veren hook sınıfının adı.</summary>
    public string HookName { get; } = hookName;

    /// <summary>Hatanın oluştuğu aşama (OnBeforeMigrateAsync / OnAfterMigrateAsync).</summary>
    public string Stage { get; } = stage;

    /// <summary>Hata oluştuğunda migration'lar uygulanmış mıydı?</summary>
    public bool MigrationsApplied { get; } = migrationsApplied;

    private static string BuildMessage(string hook, string stage, bool applied, Exception inner) =>
        applied
            ? $"Migration'lar uygulandı ancak '{hook}.{stage}' başarısız oldu: {inner.Message}"
            : $"'{hook}.{stage}' başarısız oldu; migration'lar uygulanmadı: {inner.Message}";
}
