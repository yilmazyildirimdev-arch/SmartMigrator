using Microsoft.Extensions.DependencyInjection;
using SmartMigrator.Abstractions;

namespace SmartMigrator.DependencyInjection;

internal sealed class SmartMigratorBuilder(IServiceCollection services, Type contextType, string optionsName)
    : ISmartMigratorBuilder
{
    public IServiceCollection Services { get; } = services;
    public Type ContextType { get; } = contextType;
    public string OptionsName { get; } = optionsName;
}
