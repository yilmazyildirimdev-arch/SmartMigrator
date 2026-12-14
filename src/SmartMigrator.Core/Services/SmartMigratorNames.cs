using Microsoft.EntityFrameworkCore;

namespace SmartMigrator.Services;

/// <summary>Her DbContext için ayrı adlandırılmış options kullanılır; böylece birden çok context desteklenir.</summary>
public static class SmartMigratorNames
{
    /// <summary>Verilen context tipinin options adı.</summary>
    public static string OptionsName<TContext>() where TContext : DbContext => OptionsName(typeof(TContext));

    /// <summary>Verilen context tipinin options adı.</summary>
    public static string OptionsName(Type contextType) => contextType.FullName ?? contextType.Name;
}
