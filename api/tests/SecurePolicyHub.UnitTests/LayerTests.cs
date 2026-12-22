using System.Reflection;
using SecurePolicyHub.Application;
using SecurePolicyHub.Domain;

namespace SecurePolicyHub.UnitTests;

/// <summary>The inner layers must not know about the outer ones.</summary>
public class LayerTests
{
    [Fact]
    public void Domain_depends_on_no_other_layer_and_no_framework()
    {
        var references = ReferencesOf(typeof(RuleViolationException).Assembly);

        Assert.DoesNotContain(references, name => name.StartsWith("SecurePolicyHub.", StringComparison.Ordinal));
        Assert.DoesNotContain(references, IsFramework);
    }

    [Fact]
    public void Application_depends_only_on_domain_and_no_framework()
    {
        var references = ReferencesOf(typeof(IDatabaseProbe).Assembly);

        Assert.DoesNotContain(references, name =>
            name.StartsWith("SecurePolicyHub.", StringComparison.Ordinal) && name != "SecurePolicyHub.Domain");
        Assert.DoesNotContain(references, IsFramework);
    }

    private static bool IsFramework(string name) =>
        name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
        || name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
        || name.StartsWith("Npgsql", StringComparison.Ordinal);

    private static string[] ReferencesOf(Assembly assembly) =>
        [.. assembly.GetReferencedAssemblies().Select(reference => reference.Name!)];
}
