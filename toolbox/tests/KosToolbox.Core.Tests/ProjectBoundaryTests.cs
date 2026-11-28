using System.Reflection;
using KosToolbox.Core.Persistence;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KosToolbox.Core is reached by the Native AOT engine: it must never depend on WPF or on the shared WPF project (KosToolbox.Wpf), or the engine would load WPF
/// (about 19 MB) or fail to publish.
/// </summary>
public sealed class ProjectBoundaryTests
{
    static readonly string[] Forbidden = { "KosToolbox.Wpf", "PresentationFramework", "PresentationCore", "WindowsBase" };

    [Fact]
    public void The_toolbox_Core_does_not_reference_WPF_or_the_shared_WPF_project()
    {
        var references = typeof(Log).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        Assert.Contains("System.Runtime", references); // the list was really read
        Assert.Empty(references.Intersect(Forbidden));
    }
}
