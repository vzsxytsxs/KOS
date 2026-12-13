using KosToolbox.Core.Display;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The Display Policy Service fix: the elevated request carries only its flag, and "disabled" means Start = 4.</summary>
public class DisplayPolicyTests
{
    [Fact]
    public void TheRequestCarriesNothingElse()
    {
        Monitors.Validate(new DisplayJob { EnableDisplayPolicy = true });
        Assert.Throws<InvalidOperationException>(() => Monitors.Validate(new DisplayJob { EnableDisplayPolicy = true, RestartAdapters = true }));
        Assert.Throws<InvalidOperationException>(() => Monitors.Validate(new DisplayJob { EnableDisplayPolicy = true, ScalingOverrideProduct = "SAM727E" }));
        Assert.Throws<InvalidOperationException>(() => Monitors.Validate(new DisplayJob { EnableDisplayPolicy = true, ScalingOverride = true }));
        Assert.Throws<InvalidOperationException>(() => Monitors.Validate(new DisplayJob { EnableDisplayPolicy = true, InstanceId = @"DISPLAY\SAM727E\1" }));
        Assert.Throws<InvalidOperationException>(() => Monitors.Validate(new DisplayJob { EnableDisplayPolicy = true, Override = "00" }));
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(null, false)]
    public void DisabledIsStartFour(int? start, bool disabled)
    {
        var real = Monitors.DisplayPolicyStart;
        try
        {
            Monitors.DisplayPolicyStart = () => start;
            Assert.Equal(disabled, Monitors.DisplayPolicyDisabled());
        }
        finally { Monitors.DisplayPolicyStart = real; }
    }
}
