using KosToolbox.Core.Execution;
using KosToolbox.Core.Startup;
using Xunit;

namespace KosGovernor.Core.Tests;

[Collection("ConfigStore.Root")]
public sealed class StartupBackTests : IDisposable
{
    readonly string _saved = ConfigStore.Root, _root = Path.Combine(Path.GetTempPath(), "kos-startupback-" + Guid.NewGuid().ToString("N"), "TheKOS");
    public StartupBackTests() => ConfigStore.Root = _root;
    public void Dispose()
    {
        ConfigStore.Root = _saved;
        try { Directory.Delete(Path.GetDirectoryName(_root)!, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* temp cleanup: left to the OS */ }
    }

    static StartupOffItem[] On(params string[] ids) => ids.Select(i => new StartupOffItem { Id = i, Name = i }).ToArray();
    static string[] News(params string[] ids) => StartupBack.News(On(ids)).Select(i => i.Id).ToArray();

    [Fact]
    public void EachOneIsSaidOnceUntilItIsOffAgain()
    {
        if (!Elevation.IsAdmin) return; // the engine's folder is the administrators'
        Assert.Empty(News());
        Assert.False(Directory.Exists(ConfigStore.Directory)); // nothing to say: nothing written
        Assert.Equal(["a"], News("a"));
        Assert.Empty(News("a"));      // the next sign-in
        Assert.Equal(["b"], News("a", "b"));
        Assert.Empty(News("b"));      // a was turned off again
        Assert.Equal(["a"], News("a", "b")); // and came back once more
        Assert.Empty(News("a", "b"));
    }
}
