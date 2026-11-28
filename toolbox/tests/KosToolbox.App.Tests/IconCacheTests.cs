using System.IO;
using System.Windows.Media;
using KosToolbox.Wpf;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>The shared shell-icon cache (it only reads icons through SHGetFileInfo; it never runs a file). The governor's version is the one that moved: it adds a generic program icon.</summary>
public sealed class IconCacheTests
{
    static readonly string Notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe");

    [Fact]
    public async Task A_program_with_an_icon_gives_a_frozen_image_that_is_cached()
    {
        Assert.True(File.Exists(Notepad), Notepad);
        var a = await IconCache.GetAsync(Notepad, large: false);
        Assert.NotNull(a);
        Assert.True(a!.IsFrozen); // usable on the UI thread
        Assert.Same(a, await IconCache.GetAsync(Notepad.ToUpperInvariant(), large: false)); // the path is cached without case
        Assert.NotNull(await IconCache.GetAsync(Notepad, large: true));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task No_path_gives_no_icon(string? path) => Assert.Null(await IconCache.GetAsync(path, large: false));

    [Fact]
    public async Task A_missing_file_that_is_not_a_program_gives_no_icon()
    {
        var missing = Path.Combine(Path.GetTempPath(), "kos-icon-" + Guid.NewGuid().ToString("N") + ".txt");
        Assert.Null(await IconCache.GetAsync(missing, large: false));
    }

    [Fact]
    public async Task A_program_that_can_not_be_read_gets_the_generic_program_icon()
    {
        // The change the toolbox gets from taking the governor's version: it used to show nothing for such a program.
        var missing = Path.Combine(Path.GetTempPath(), "kos-icon-" + Guid.NewGuid().ToString("N") + ".exe");
        Assert.NotNull(await IconCache.GetAsync(missing, large: false));
        Assert.NotNull(await IconCache.GenericAsync());
    }
}
