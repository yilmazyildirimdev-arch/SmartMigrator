using Microsoft.Extensions.DependencyInjection;

namespace SmartMigrator.Abstractions;

/// <summary>
/// <c>AddSmartMigrator&lt;TContext&gt;()</c> çağrısından dönen ve zincirleme yapılandırmaya
/// (ör. <c>.UseSqlServerBackup()</c>, <c>.AddHook&lt;T&gt;()</c>) olanak veren yapı.
/// </summary>
public interface ISmartMigratorBuilder
{
    /// <summary>Servis koleksiyonu.</summary>
    IServiceCollection Services { get; }

    /// <summary>Yapılandırılan DbContext tipi.</summary>
    Type ContextType { get; }

    /// <summary>Bu context'e ait ayarların adlandırılmış options adı.</summary>
    string OptionsName { get; }
}
