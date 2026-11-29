using System.Reflection;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>KosGovernor.Core is what the Native AOT engine runs: it must not depend on WPF or on the shared WPF project (KosToolbox.Wpf).</summary>
public sealed class ProjectBoundaryTests
{
    [Fact]
    public void The_governor_Core_does_not_reference_WPF_or_the_shared_WPF_project()
    {
        var references = typeof(ConfigStore).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        Assert.Contains("KosToolbox.Core", references); // the list was really read
        Assert.Empty(references.Intersect(new[] { "KosToolbox.Wpf", "PresentationFramework", "PresentationCore", "WindowsBase" }));
    }
}
