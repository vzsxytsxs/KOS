using KosToolbox.Core.SystemInfo;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>The governor's mask formatter is the toolbox's (one implementation): the edges both used to carry their own copy of.</summary>
public sealed class CpuFormatTests
{
    [Theory]
    [InlineData(0UL, "")]
    [InlineData(0b101UL, "0,2")]
    [InlineData(0b110100111UL, "0-2,5,7-8")]
    [InlineData(1UL << 63, "63")]
    [InlineData((1UL << 63) | (1UL << 62), "62-63")]
    [InlineData(ulong.MaxValue, "0-63")]
    public void The_governors_format_is_the_toolbox_format(ulong mask, string expected)
    {
        Assert.Equal(expected, CpuSpec.FormatList(mask));
        Assert.Equal(expected, Cpus.Format(mask));
    }
}
