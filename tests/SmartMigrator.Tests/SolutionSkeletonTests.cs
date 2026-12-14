using SmartMigrator.Options;

namespace SmartMigrator.Tests;

public class SolutionSkeletonTests
{
    [Fact]
    public void Core_assembly_does_not_reference_AspNetCore()
    {
        var core = typeof(SmartMigratorOptions).Assembly;
        var refs = core.GetReferencedAssemblies().Select(a => a.Name ?? "");
        Assert.DoesNotContain(refs, n => n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Core_assembly_does_not_reference_SqlServer()
    {
        var core = typeof(SmartMigratorOptions).Assembly;
        var refs = core.GetReferencedAssemblies().Select(a => a.Name ?? "");
        Assert.DoesNotContain(refs, n => n.Contains("SqlServer", StringComparison.OrdinalIgnoreCase));
    }
}
