using KosGovernor.Core;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Phase 17b, A4 (b): KOS Governor's list reads every service every 2 s instead of every 500 ms.</summary>
public sealed class ServiceCacheTests
{
    long _ms = 10_000, _fileTime = 1_000;
    int _reads;
    Dictionary<int, List<HostedService>> _now = new();

    ServiceCache Cache() => new(() => { _reads++; return _now.ToDictionary(p => p.Key, p => p.Value.ToList()); }, () => _ms, () => _fileTime);

    static List<HostedService> Svc(params string[] names) => names.Select(n => new HostedService(n, n)).ToList();

    [Fact]
    public void ReadsOnFirstUseThenOnlyWhenTwoSecondsOld()
    {
        var cache = Cache();
        Assert.Empty(cache.For(4242, 500)); // nothing read yet
        _now[4242] = Svc("Dnscache");
        cache.Refresh();
        Assert.Equal(1, _reads);
        Assert.Equal("Dnscache", Assert.Single(cache.For(4242, 500)).Name);

        _now[4242] = Svc("Dnscache", "WinRM");
        _ms += 500; cache.Refresh();
        _ms += 1499; cache.Refresh();
        Assert.Equal(1, _reads);                         // 1.999 s: the last reading still answers
        Assert.Single(cache.For(4242, 500));
        _ms += 1; cache.Refresh();
        Assert.Equal(2, _reads);                         // 2 s
        Assert.Equal(2, cache.For(4242, 500).Count);
    }

    [Fact]
    public void BackOnScreenItReadsAtOnceAndKeepsAnsweringUntilThen()
    {
        var cache = Cache();
        _now[4242] = Svc("Dnscache");
        cache.Refresh();
        _now[4242] = Svc("WinRM");
        cache.Invalidate();
        Assert.Equal("Dnscache", Assert.Single(cache.For(4242, 500)).Name); // no blank list between the two
        cache.Refresh();
        Assert.Equal(2, _reads);
        Assert.Equal("WinRM", Assert.Single(cache.For(4242, 500)).Name);
        cache.Refresh();
        Assert.Equal(2, _reads);                         // and then every 2 s again
    }

    [Fact]
    public void AProcessStartedAfterTheReadingGetsNoneOfItsServices()
    {
        var cache = Cache();
        _now[4242] = Svc("Dnscache");
        _fileTime = 2_000;
        cache.Refresh();
        Assert.Single(cache.For(4242, 1_999));
        Assert.Single(cache.For(4242, 2_000));
        Assert.Empty(cache.For(4242, 2_001));           // the id was reused by a newer process: not the old one's services
        Assert.Empty(cache.For(7, 1_000));              // hosts nothing
    }
}
