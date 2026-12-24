using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Phase 26d's phone keyboard, the engine's side: what a phone may send, when it is taken, and the lines to and from the
/// couch app.</summary>
public sealed class CouchTypingTests
{
    [Theory]
    [InlineData("", true)]
    [InlineData("Half-Life 2: Épisode", true)]
    [InlineData("🎮 go", true)]
    [InlineData("a\tb", false)]        // a tab would be another field of the app's line
    [InlineData("a\nb", false)]
    [InlineData("a\r", false)]
    [InlineData("a\0", false)]
    [InlineData("a\u007f", false)]
    [InlineData("a\u0085", false)]     // C1
    [InlineData("a\u2028b", false)]
    [InlineData("a\u2029b", false)]
    [InlineData(null, false)]
    public void APhonesText_IsOneLineOfPrintableText(string? text, bool valid) => Assert.Equal(valid, CouchTyping.Valid(text));

    [Fact] // not theory data: the runner would turn a lone surrogate into U+FFFD
    public void APhonesText_HasNoHalfOfAPair()
    {
        Assert.False(CouchTyping.Valid("a\ud83c"));
        Assert.False(CouchTyping.Valid("\ud83c a"));
        Assert.False(CouchTyping.Valid("\udfae a"));
    }

    [Fact]
    public void APhonesText_IsAtMost200Units()
    {
        Assert.True(CouchTyping.Valid(new string('a', 200)));
        Assert.False(CouchTyping.Valid(new string('a', 201)));
    }

    [Fact]
    public void AText_IsTakenOnlyWhileTheFieldIsOpen_FourWaitingAtMost_AndDroppedWhenItCloses()
    {
        var typing = new CouchTyping();
        var (changes, arrivals) = (0, 0);
        (typing.Changed, typing.Arrived) = (() => changes++, () => arrivals++);
        Assert.Equal("type-closed", typing.Offer("a", false));
        typing.Set(true);
        typing.Set(true);
        Assert.Equal((true, 1), (typing.Open, changes)); // told once
        for (var i = 0; i < CouchTyping.MaxWaiting; i++) Assert.Null(typing.Offer($"t{i}", i == 3));
        Assert.Equal("type-busy", typing.Offer("more", false));
        Assert.Equal(CouchTyping.MaxWaiting, arrivals);
        Assert.True(typing.Take(out var first));
        Assert.Equal(("t0", false), first);
        typing.Set(false);
        Assert.Equal((false, 2), (typing.Open, changes));
        Assert.False(typing.Take(out _));
        Assert.Equal("type-closed", typing.Offer("late", true));
    }

    [Theory]
    [InlineData("field\t1", 1)]
    [InlineData("field\t0", 0)]
    public void TheAppSaysItsFieldOpenedOrClosed_OnlyWithCouchModeOpen(string line, int value)
    {
        var verb = CouchVerb.Parse(line)!.Value;
        Assert.Equal((CouchVerbKind.Field, value), (verb.Kind, verb.Value));
        Assert.False(verb.AllowedWhen(false));
    }

    [Theory]
    [InlineData("field")]
    [InlineData("field\t2")]
    [InlineData("field\t1\tx")]
    public void AnyOtherFieldLine_IsRefused(string line) => Assert.Null(CouchVerb.Parse(line));

    [Fact]
    public void TheFieldsClosing_IsNeverHeldBack() => Assert.Equal(0, CouchPace.IntervalMs(CouchVerbKind.Field));

    [Fact]
    public void TheTextGoesToTheApp_WithWhetherItWasConfirmed()
    {
        Assert.Equal("typed\t0\tzel da", CouchLines.Typed("zel da", false));
        Assert.Equal("typed\t1\t", CouchLines.Typed("", true));
    }

    [Fact]
    public void TheState_SaysTheFieldOpenedAndClosed()
    {
        var closed = PhoneSnapshot.Empty;
        var open = closed with { Typing = true, TypingLabel = "Search games" };
        Assert.Equal((true, "Search games"), (open.Delta(closed)!.Typing, open.Delta(closed)!.TypingLabel));
        Assert.Equal((false, ""), (closed.Delta(open)!.Typing, closed.Delta(open)!.TypingLabel));
        Assert.Null(open.Delta(open));
    }
}
