using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>The engine's side of the phone API's version 2 that needs no hardware: what the phone sees of the library, and the MAC lookup.</summary>
public sealed class PhoneHostV2Tests
{
    [Fact]
    public void AnAddedGamesPathNeverReachesThePhone()
    {
        var id = GameLibrary.AddedId(@"D:\Games\Secret Project\game.exe");
        var phone = EnginePhoneHost.PhoneId(id);
        Assert.Matches("^added:[0-9a-f]{12}$", phone);
        Assert.DoesNotContain("secret", phone);
        Assert.Equal(phone, EnginePhoneHost.PhoneId(id));                      // the same every time: the phone can ask for it again
        Assert.NotEqual(phone, EnginePhoneHost.PhoneId(GameLibrary.AddedId(@"D:\Games\Other\game.exe")));
        Assert.Equal("steam:730", EnginePhoneHost.PhoneId("steam:730"));
    }

    [Fact]
    public void TheLibraryGoesNewestPlayedFirstWithEachGamesOwnProfile()
    {
        var config = new GovernorConfig();
        config.AutoGamemode.PerGame = [new PerGameSettings { Name = "cs2", Profile = "Competitive" }, new PerGameSettings { Name = "valorant", Dpi = 800 }];
        var library = new List<LibraryGame>
        {
            new() { Id = "riot:valorant.live", Name = "VALORANT", Launcher = "Riot", Programs = ["valorant"] },
            new() { Id = "steam:730", Name = "Counter-Strike 2", Launcher = "Steam", Programs = ["cs2"], LastPlayed = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc) },
            new() { Id = "steam:440", Name = "Team Fortress 2", Launcher = "Steam", LastPlayed = new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc) },
        };
        var games = EnginePhoneHost.Games(library, config);
        Assert.Equal(["steam:440", "steam:730", "riot:valorant.live"], games.Select(g => g.Id));
        Assert.Equal(new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds(), games[0].LastPlayed);
        Assert.Equal(0, games[2].LastPlayed);                                   // never played: 0
        Assert.Equal(["", "Competitive", ""], games.Select(g => g.Profile));    // settings without a profile: the active one
        var many = Enumerable.Range(0, 400).Select(i => new LibraryGame { Id = $"steam:{i}", Name = $"G{i}", Launcher = "Steam" }).ToList();
        Assert.Equal(PhoneServer.MaxGames, EnginePhoneHost.Games(many, config).Length);
    }

    [Fact]
    public void TheMacIsTheAdaptersThatHasTheAddress()
    {
        var adapters = NetworkInterface.GetAllNetworkInterfaces();
        Assert.Equal("", EnginePhoneHost.Mac(IPAddress.Loopback, adapters));
        Assert.Equal("", EnginePhoneHost.Mac(IPAddress.Parse("203.0.113.7"), adapters));
        var real = adapters.Where(a => a.OperationalStatus == OperationalStatus.Up && a.GetPhysicalAddress().GetAddressBytes().Length == 6)
            .SelectMany(a => a.GetIPProperties().UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork).Select(u => (a, u.Address))).FirstOrDefault();
        if (real.a is null) return; // shortcut: a PC without a running Ethernet/Wi-Fi adapter (some CI machines) checks only the cases above
        var expected = string.Join(':', real.a.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2")));
        Assert.Equal(expected, EnginePhoneHost.Mac(real.Address, adapters));
        Assert.Equal(expected, EnginePhoneHost.Mac(real.Address.MapToIPv6(), adapters)); // as a dual-stack socket reports it
        Assert.Matches("^([0-9A-F]{2}:){5}[0-9A-F]{2}$", expected);
    }
}
