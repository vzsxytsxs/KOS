using KosToolbox.Core.Gpu;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Couch mode's host (phase 26c): whatever ends the couch puts back a switch of screens nobody answered. The app going away, the
/// user leaving, the answer "go back" and the engine stopping are asked of the host itself, with no engine, no app and its thread
/// never started. The switch is made on the display the test holds, over CouchDisplayTests' fake screens, and the host is given
/// that display: no real screen is read or changed, whatever the host does.
/// </summary>
public sealed class CouchHostTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "kos-couch-host-" + Guid.NewGuid().ToString("N"));
    readonly CouchDisplayTests.Screens _screens;
    readonly CouchDisplay _display;
    readonly CouchHost _host;
    string Journal => Path.Combine(_folder, "couch-display.json");

    public CouchHostTests()
    {
        Directory.CreateDirectory(_folder);
        _screens = new(Journal);
        _display = new(_screens, Journal);
        _host = new(null!, null!, _display);
        Assert.True(_display.Switch(DisplayWhere.One, 0)); // two screens, each with its own picture: one now, and the count runs
        Assert.True(File.Exists(Journal));
    }

    public void Dispose()
    {
        _host.Dispose();
        Directory.Delete(_folder, true);
    }

    void AssertBack()
    {
        Assert.Equal(["set One", "restore"], _screens.Did);
        Assert.False(_display.Pending);
        Assert.False(File.Exists(Journal));
    }

    [Fact]
    public void TheAppGone_TheScreensGoBackAtOnce()
    {
        _host.Forget();
        AssertBack();
    }

    [Fact]
    public void TheUserLeavingTheCouch_PutsThemBack()
    {
        _host.InCouch = true;
        _host.Handle("left", 1000);
        AssertBack();
        Assert.False(_host.InCouch);
    }

    [Fact]
    public void TheAnswerGoBack_PutsThemBack()
    {
        _host.InCouch = true;
        _host.Handle("display-back", 1000);
        AssertBack();
    }

    [Fact]
    public void TheEngineStopping_PutsThemBack()
    {
        _host.End();
        AssertBack();
    }

    [Fact]
    public void TheAnswerKeep_LeavesThemAsSwitched_WhateverEndsTheCouchLater()
    {
        _host.InCouch = true;
        _host.Handle("display-keep", 1000);
        Assert.False(_display.Pending);
        Assert.False(File.Exists(Journal));
        _host.Handle("left", 2000);
        _host.Forget();
        _host.End();
        Assert.Equal(["set One"], _screens.Did);
    }

    [Fact]
    public void KeepAskedWhileTheCouchIsClosed_IsNoAnswer()
    {
        _host.Handle("display-keep", 1000); // a stray line behind a game: the count goes on, and the screens go back by themselves
        Assert.True(_display.Pending);
        Assert.True(File.Exists(Journal));
    }
}
