using KosToolbox.Core.Gpu;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Where the picture is shown (couch mode's Display block, phase 26c), read from the bytes Windows gives for the screens that are
/// on: one screen, each its own picture, or the same on all; one screen taken alone out of a layout; the screens connected. From
/// sample bytes: no real screen is read or changed here.
/// </summary>
public class DisplayLayoutTests
{
    const uint None = 0xFFFFFFFF;

    /// A path as QueryDisplayConfig gives it, 72 bytes: the source (adapter, id, its mode's index, flags), the target (adapter, id,
    /// its mode's index, ..., scaling at 44, ..., available at 60, flags), the path's flags. Every byte this code doesn't name is
    /// filled with `fill`, to see that it is carried as it is.
    static byte[] PathOf(uint source, uint target, uint sourceMode = None, uint targetMode = None, bool available = true, uint adapter = 7, byte fill = 0)
    {
        var path = new byte[72];
        Array.Fill(path, fill);
        void Put(uint value, int at) => BitConverter.GetBytes(value).CopyTo(path, at);
        Put(adapter, 0); Put(0, 4); Put(source, 8); Put(sourceMode, 12);
        Put(adapter, 20); Put(0, 24); Put(target, 28); Put(targetMode, 32);
        Put(available ? 1u : 0, 60);
        return path;
    }

    /// A mode, 64 bytes, told from the others by what fills it.
    static byte[] Mode(byte tag) => Enumerable.Repeat(tag, 64).ToArray();

    static DisplayLayout Layout(byte[][] paths, params byte[][] modes) => new([.. paths.SelectMany(p => p)], [.. modes.SelectMany(m => m)]);

    [Fact]
    public void OnePath_IsOneScreen()
    {
        Assert.Equal(DisplayWhere.One, DisplaySettings.Where(Layout([PathOf(0, 100)])));
        Assert.Equal(DisplayWhere.One, DisplaySettings.Where(Layout([]))); // Windows gave none: nothing else to call it
    }

    [Fact]
    public void TwoPathsFromTwoSources_AreTwoPictures_AndFromOneSourceTheSamePictureTwice()
    {
        Assert.Equal(DisplayWhere.Extend, DisplaySettings.Where(Layout([PathOf(0, 100), PathOf(1, 101)])));
        Assert.Equal(DisplayWhere.Duplicate, DisplaySettings.Where(Layout([PathOf(0, 100), PathOf(0, 101)])));
        Assert.Equal(DisplayWhere.Duplicate, DisplaySettings.Where(Layout([PathOf(3, 100), PathOf(3, 101)]))); // whichever source it is
        // a source is its adapter and its number: the same number on another adapter is another picture
        Assert.Equal(DisplayWhere.Extend, DisplaySettings.Where(Layout([PathOf(0, 100, adapter: 7), PathOf(0, 101, adapter: 8)])));
        // three screens, two of them with the same picture: the picture is duplicated
        Assert.Equal(DisplayWhere.Duplicate, DisplaySettings.Where(Layout([PathOf(0, 100), PathOf(1, 101), PathOf(1, 102)])));
        Assert.Equal(DisplayWhere.Extend, DisplaySettings.Where(Layout([PathOf(0, 100), PathOf(1, 101), PathOf(2, 102)])));
    }

    [Fact]
    public void OneScreenAlone_IsItsPathWithItsTwoModes_NumberedAnew()
    {
        // two screens, each its own picture: the first uses modes 1 (source) and 0 (target), the second 3 and 2
        var layout = Layout([PathOf(0, 100, 1, 0, fill: 0xA1), PathOf(1, 101, 3, 2, fill: 0xB2)], Mode(10), Mode(11), Mode(12), Mode(13));
        var second = DisplaySettings.Only(layout, 1);
        Assert.Equal(PathOf(1, 101, 0, 1, fill: 0xB2), second.Paths); // every other byte as Windows gave it
        Assert.Equal([.. Mode(13), .. Mode(12)], second.Modes);       // its source mode, then its target mode
        var first = DisplaySettings.Only(layout, 0);
        Assert.Equal(PathOf(0, 100, 0, 1, fill: 0xA1), first.Paths);
        Assert.Equal([.. Mode(11), .. Mode(10)], first.Modes);
        // the layout it was taken from isn't changed
        Assert.Equal(PathOf(1, 101, 3, 2, fill: 0xB2), layout.Paths[72..]);
    }

    [Fact]
    public void OneScreenOutOfTwoWithTheSamePicture_KeepsTheSharedSourceMode()
    {
        var layout = Layout([PathOf(0, 100, 0, 1), PathOf(0, 101, 0, 2)], Mode(20), Mode(21), Mode(22));
        var second = DisplaySettings.Only(layout, 1);
        Assert.Equal(PathOf(0, 101, 0, 1), second.Paths);
        Assert.Equal([.. Mode(20), .. Mode(22)], second.Modes);
    }

    [Fact]
    public void AModeThatIsntThere_StaysNone()
    {
        // no source mode: the target's is the only one, and is the first
        var layout = Layout([PathOf(0, 100, None, 1)], Mode(30), Mode(31));
        var only = DisplaySettings.Only(layout, 0);
        Assert.Equal(PathOf(0, 100, None, 0), only.Paths);
        Assert.Equal(Mode(31), only.Modes);
        // an index past the modes Windows gave is no mode either (never read past the end)
        var wrong = DisplaySettings.Only(Layout([PathOf(0, 100, 2, 0xFFFFFFFE)], Mode(30), Mode(31)), 0);
        Assert.Equal(PathOf(0, 100, None, None), wrong.Paths);
        Assert.Empty(wrong.Modes);
    }

    [Fact]
    public void TheScreensConnected_AreTheTargetsWindowsCanUse_EachOnce()
    {
        // every source with every target, as Windows lists them: two screens can be used, a third connector has nothing on it
        byte[][] all =
        [
            PathOf(0, 100), PathOf(1, 100), PathOf(0, 101), PathOf(1, 101),
            PathOf(0, 102, available: false), PathOf(1, 102, available: false),
        ];
        Assert.Equal(2, DisplaySettings.Connected([.. all.SelectMany(p => p)]));
        Assert.Equal(1, DisplaySettings.Connected(PathOf(0, 100)));
        Assert.Equal(0, DisplaySettings.Connected(PathOf(0, 100, available: false)));
        Assert.Equal(0, DisplaySettings.Connected([]));
        // a target is its adapter and its number: the same number on another graphics card is another screen
        Assert.Equal(2, DisplaySettings.Connected([.. PathOf(0, 100, adapter: 7), .. PathOf(0, 100, adapter: 8)]));
    }

    /// <summary>Bytes that can't be a layout are told apart before Windows is asked anything (what couch mode puts back comes from
    /// a file: couch-display.json). Only the check runs here: no test gives Windows a layout.</summary>
    [Theory]
    [InlineData(72, 0, true)]
    [InlineData(72, 64, true)]
    [InlineData(144, 192, true)]
    [InlineData(0, 0, false)]
    [InlineData(0, 64, false)]
    [InlineData(71, 64, false)]
    [InlineData(73, 64, false)]
    [InlineData(72, 63, false)]
    [InlineData(144, 65, false)]
    public void OnlyWholePathsAndModes_AreALayout(int paths, int modes, bool layout) =>
        Assert.Equal(layout, DisplaySettings.IsLayout(new DisplayLayout(new byte[paths], new byte[modes])));
}
