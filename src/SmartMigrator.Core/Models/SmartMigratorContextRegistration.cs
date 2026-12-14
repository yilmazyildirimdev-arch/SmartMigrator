namespace SmartMigrator.Models;

/// <summary>SmartMigrator'a kaydedilmiş bir DbContext. Tüm context'leri listelemek için DI'a eklenir.</summary>
public sealed record SmartMigratorContextRegistration(Type ContextType);
