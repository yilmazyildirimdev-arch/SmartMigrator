namespace SmartMigrator.Tests;

/// <summary>Faz 1: iskeletin derlenip test çalıştırıcısının ayağa kalktığını doğrular.</summary>
public class SolutionSkeletonTests
{
    [Fact]
    public void Core_assembly_does_not_reference_AspNetCore()
    {
        var core = typeof(SmartMigrator.Core.AssemblyMarker).Assembly;
        var refs = core.GetReferencedAssemblies().Select(a => a.Name ?? "");
        Assert.DoesNotContain(refs, n => n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }
}
