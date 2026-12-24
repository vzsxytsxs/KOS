using System.Text.Json;
using System.Text.RegularExpressions;
using KosToolbox.Core.Apps;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Setup;

/// <summary>
/// A program on the Setup page. <see cref="Resolve"/> returns the link to the current installer (always from the vendor or from
/// what the vendor publishes); <see cref="Detect"/> recognizes the installation by its name in "Programs and Features".
/// </summary>
public sealed record SetupApp(string Id, string Name, string Category, string Description)
{
    public Func<HttpClient, CancellationToken, Task<string>>? Resolve { get; init; }
    /// <summary>Newest released version (GitHub release or winget manifest), for Install › Updates; null = the source has none to compare.</summary>
    public Func<HttpClient, CancellationToken, Task<string>>? Latest { get; init; }
    /// <summary>
    /// winget package id. Without a pinned download the program installs through winget (the winget repository, not checked by KOS), only
    /// on a click; with one, the id only lets Install › More programs show the program through this card.
    /// </summary>
    public string? Winget { get; init; }
    /// <summary>The license page of a program that installs through winget (from its winget manifest); null = the manifest names none.</summary>
    public string? LicenseUrl { get; init; }
    /// <summary>Installs through winget: a winget id and no pinned download, Store link or versions.</summary>
    public bool InstallsThroughWinget => Winget is not null && Resolve is null && StoreUrl is null && Variants.Length == 0;
    /// <summary>File name when the server doesn't provide one (link without a file name).</summary>
    public string FileName { get; init; } = "setup.exe";
    /// <summary>Case-insensitive expressions for the name in "Programs and Features".</summary>
    public string[] Detect { get; init; } = Array.Empty<string>();
    /// <summary>Installer inside the downloaded .zip (expression over the file name).</summary>
    public string? ZipEntry { get; init; }
    /// <summary>The downloaded file is already the program (no installer).</summary>
    public bool Portable { get; init; }
    /// <summary>Required Authenticode signer (certificate simple name). Portables need one: they sit in the user's Downloads, where any signed file could be dropped.</summary>
    public string? Publisher { get; init; }
    /// <summary>Only exists on the Microsoft Store: the card opens Install › Microsoft Store with this link instead of downloading.</summary>
    public string? StoreUrl { get; init; }
    /// <summary>The developer publishes the installer without a digital signature: the page explains instead of showing an error (opening still asks for confirmation).</summary>
    public bool Unsigned { get; init; }
    /// <summary>Versions chosen in a dialog (each one's Category = group in the dialog); the card itself downloads nothing.</summary>
    public SetupApp[] Variants { get; init; } = Array.Empty<SetupApp>();
    /// <summary>Only one version at a time (e.g. Spotify and SpotX touch the same installation).</summary>
    public bool SingleVariant { get; init; }
    /// <summary>Icon (Assets\Setup\{Icon}.png); default: the Id.</summary>
    public string? Icon { get; init; }
    /// <summary>Installer arguments (.ps1 scripts, silent switches; with <see cref="ThenRun"/>, the arguments of that program).</summary>
    public string[] Arguments { get; init; } = Array.Empty<string>();
    /// <summary>The download is a self-extracting package: it is unpacked quietly (/Q /T:folder) and this program inside it runs, only if it is signed by the same required publisher.</summary>
    public string? ThenRun { get; init; }
    /// <summary>File that must also exist to count as installed (environment variables expanded).</summary>
    public string? DetectFile { get; init; }
    /// <summary>Expression over the installed version that must also match (e.g. the old-theme SpotX pins Spotify 1.2.13).</summary>
    public string? DetectVersion { get; init; }

    /// <summary>
    /// Why the program can't be downloaded or installed, or null: a download the manifest hasn't pinned, or a card whose versions are all
    /// unavailable. The Microsoft Store card only opens the Store.
    /// </summary>
    public string? UnavailableReason =>
        StoreUrl is not null ? null
        : Variants.Length > 0 ? (Variants.All(v => v.UnavailableReason is not null) ? Txt.SetupVersionsUnavailable : null)
        : Resolve is not null ? DownloadManifest.Unavailable(Id)
        : null;
}

public static class SetupCatalog
{
    static string Runtimes => Txt.SetupCatRuntimes;
    static string Browsers => Txt.SetupCatBrowsers;
    static string Social => Txt.SetupCatSocial;
    static string Launchers => Txt.SetupCatLaunchers;
    static string Tools => Txt.SetupCatTools;
    static string Peripherals => Txt.SetupCatPeripherals;
    static string Versions => Txt.SetupCatVersions;
    static string ModClients => Txt.SetupCatModClients;
    const string SpotXGroup = "SpotX";

    /// <summary>The link is the download manifest's (pinned with its SHA-256 and publisher): an app that is not pinned throws and is shown as unavailable. Nothing is resolved from a vendor's "latest".</summary>
    static Func<HttpClient, CancellationToken, Task<string>> PinnedLink(string id) => (_, _) => Task.FromResult(DownloadManifest.Require(id).Url!);

    /// <summary>The version KOS pinned, for Install › Updates.</summary>
    static Func<HttpClient, CancellationToken, Task<string>> PinnedVersion(string id) =>
        (_, _) => Task.FromResult(DownloadManifest.Require(id).Version ?? throw new DownloadUnavailableException(Txt.DownloadNotPinned(id)));

    static SetupApp DiscordChannel(string channel, string label, string suffix, string? winget = null) =>
        new($"discord-{channel}", $"Discord {label}", Versions, Txt.SetupDescDiscordChannel(label.ToLowerInvariant()))
        {
            // The channels with a winget package install through it; the others download from Discord.
            Resolve = winget is null ? PinnedLink($"discord-{channel}") : null,
            FileName = $"Discord{suffix.Trim()}Setup.exe", Detect = new[] { $"^Discord{suffix}$" }, Icon = "discord", Winget = winget,
            LicenseUrl = winget is null ? null : "https://discord.com/terms",
        };

    /// <summary>
    /// SpotX (github.com/SpotX-Official/SpotX): run.ps1 with the parameters of the official Install_*.bat, plus podcasts and
    /// ad sections off the home. Counts as installed when Spotify has the backup that SpotX creates when applying.
    /// </summary>
    static SetupApp SpotX(string id, string name, string version, params string[] themeArgs) =>
        new(id, name, SpotXGroup, Txt.SetupDescSpotX)
        {
            Resolve = PinnedLink(id), FileName = "SpotX-run.ps1", Icon = "spotify", Unsigned = true,
            Arguments = themeArgs.Concat(new[] { "-podcasts_off", "-adsections_off", "-no_pause" }).ToArray(),
            Detect = new[] { "^Spotify$" }, DetectFile = @"%APPDATA%\Spotify\Apps\xpui.bak", DetectVersion = version,
        };

    static readonly string[] Silent14 = { "/install", "/quiet", "/norestart" };

    /// <summary>One of Microsoft's Visual C++ runtime installers (pinned in the download manifest under <paramref name="id"/>), run silently.</summary>
    static SetupApp VcRuntime(string id, string label, string detect, string[] silent) =>
        new SetupApp(id, $"Visual C++ {label}", Versions, Txt.SetupDescVcRuntime(label)) { FileName = $"{id}.exe", Detect = new[] { detect }, Arguments = silent, Icon = "dotnet" }.Pinned();

    // Built once per language (their names and descriptions are Txt texts), so a language chosen in the first-boot assistant reaches the Install
    // page of the same process.
    static readonly Lazy<SetupApp[]> AppsEnglish = new(() => BuildApps(false)), AppsPortuguese = new(() => BuildApps(true));
    public static IReadOnlyList<SetupApp> Apps => UiLanguage.IsPortuguese ? AppsPortuguese.Value : AppsEnglish.Value;

    static SetupApp[] BuildApps(bool portuguese)
    {
        using var _ = UiLanguage.Use(portuguese);
        return new SetupApp[]
    {
        new("vcredist", Txt.SetupNameVcRuntimes, Runtimes, Txt.SetupDescVcredist)
        {
            Icon = "dotnet",
            Variants = new[]
            {
                VcRuntime("vc14-x64", "2015-2022 (64-bit)", @"^Microsoft Visual C\+\+ (2015-20\d\d|v14) (x64 Redistributable|Redistributable \(x64\))", Silent14),
                VcRuntime("vc14-x86", "2015-2022 (32-bit)", @"^Microsoft Visual C\+\+ (2015-20\d\d|v14) (x86 Redistributable|Redistributable \(x86\))", Silent14),
                VcRuntime("vc2013-x64", "2013 (64-bit)", @"^Microsoft Visual C\+\+ 2013 Redistributable \(x64\)", Silent14),
                VcRuntime("vc2013-x86", "2013 (32-bit)", @"^Microsoft Visual C\+\+ 2013 Redistributable \(x86\)", Silent14),
                VcRuntime("vc2012-x64", "2012 (64-bit)", @"^Microsoft Visual C\+\+ 2012 Redistributable \(x64\)", Silent14),
                VcRuntime("vc2012-x86", "2012 (32-bit)", @"^Microsoft Visual C\+\+ 2012 Redistributable \(x86\)", Silent14),
                VcRuntime("vc2010-x64", "2010 (64-bit)", @"^Microsoft Visual C\+\+ 2010 +x64 Redistributable", new[] { "/q", "/norestart" }),
                VcRuntime("vc2010-x86", "2010 (32-bit)", @"^Microsoft Visual C\+\+ 2010 +x86 Redistributable", new[] { "/q", "/norestart" }),
                VcRuntime("vc2008-x64", "2008 (64-bit)", @"^Microsoft Visual C\+\+ 2008 Redistributable - x64", new[] { "/q" }),
                VcRuntime("vc2008-x86", "2008 (32-bit)", @"^Microsoft Visual C\+\+ 2008 Redistributable - x86", new[] { "/q" }),
                VcRuntime("vc2005-x64", "2005 (64-bit)", @"^Microsoft Visual C\+\+ 2005 Redistributable \(x64\)", new[] { "/q" }),
                VcRuntime("vc2005-x86", "2005 (32-bit)", @"^Microsoft Visual C\+\+ 2005 Redistributable$", new[] { "/q" }),
            },
        },
        new SetupApp("directx-jun2010", Txt.SetupNameDirectX, Runtimes, Txt.SetupDescDirectxJun2010)
        {
            Winget = "Microsoft.DirectX", FileName = "directx_Jun2010_redist.exe", Icon = "dotnet", ThenRun = "DXSETUP.exe", Arguments = new[] { "/silent" },
            // The runtime has no "Programs and Features" entry: any entry matches "." and the file decides.
            DetectFile = @"%windir%\System32\d3dx9_43.dll", Detect = new[] { "." },
        }.Pinned(),

        new("chrome", "Google Chrome", Browsers, Txt.SetupDescChrome) { Winget = "Google.Chrome", LicenseUrl = "https://www.google.com/chrome/terms/", Detect = new[] { "^Google Chrome$" } },
        new SetupApp("firefox", "Mozilla Firefox", Browsers, Txt.SetupDescFirefox) { Winget = "Mozilla.Firefox", FileName = "Firefox Setup.exe", Detect = new[] { "^Mozilla Firefox" } }.Pinned(),
        new SetupApp("brave", "Brave", Browsers, Txt.SetupDescBrave) { Winget = "Brave.Brave", FileName = "BraveBrowserStandaloneSilentSetup.exe", Detect = new[] { "^Brave$" } }.Pinned(),
        new("edge", "Microsoft Edge", Browsers, Txt.SetupDescEdge) { Winget = "Microsoft.Edge", LicenseUrl = "https://www.microsoft.com/en-us/servicesagreement", Detect = new[] { "^Microsoft Edge$" } },
        new("thorium", "Thorium", Browsers, Txt.SetupDescThorium) { Winget = "Alex313031.Thorium", Resolve = PinnedLink("thorium"), Latest = PinnedVersion("thorium"), FileName = "thorium_mini_installer.exe", Detect = new[] { "^Thorium$" }, Unsigned = true },
        new SetupApp("librewolf", "LibreWolf", Browsers, Txt.SetupDescLibrewolf) { Winget = "LibreWolf.LibreWolf", FileName = "librewolf-setup.exe", Detect = new[] { "^LibreWolf" } }.Pinned(),
        new SetupApp("ungoogled-chromium", "Ungoogled Chromium", Browsers, Txt.SetupDescUngoogledChromium) { Winget = "eloston.ungoogled-chromium", FileName = "ungoogled-chromium_installer_x64.exe", Detect = new[] { "^Chromium$", "^Ungoogled" }, Unsigned = true }.Pinned(),
        new("chromium", "Chromium", Browsers, Txt.SetupDescChromium) { Winget = "Hibbiki.Chromium", LicenseUrl = "https://chromium.googlesource.com/chromium/src.git/+/refs/heads/master/LICENSE", Detect = new[] { "^Chromium$" }, Icon = "ungoogled-chromium" },

        new("discord", "Discord", Social, Txt.SetupDescDiscord)
        {
            Variants = new[]
            {
                DiscordChannel("stable", "Stable", "", "Discord.Discord"), DiscordChannel("ptb", "PTB", " PTB"), DiscordChannel("canary", "Canary", " Canary", "Discord.Discord.Canary"), DiscordChannel("development", "Development", " Development"),
                new SetupApp("vesktop", "Vesktop", ModClients, Txt.SetupDescVesktop) { FileName = "Vesktop-Setup.exe", Detect = new[] { "^Vesktop" }, Unsigned = true }.Pinned(),
                new SetupApp("equibop", "Equibop", ModClients, Txt.SetupDescEquibop) { FileName = "Equibop-Setup.exe", Detect = new[] { "^Equibop" }, Unsigned = true }.Pinned(),
                new SetupApp("legcord", "Legcord", ModClients, Txt.SetupDescLegcord) { FileName = "Legcord-win-x64.exe", Detect = new[] { "^Legcord" }, Unsigned = true }.Pinned(),
            },
        },
        new("spotify", "Spotify", Social, Txt.SetupDescSpotify)
        {
            SingleVariant = true,
            Variants = new[]
            {
                new SetupApp("spotify-stable", "Spotify", Versions, Txt.SetupDescSpotifyStable) { Winget = "Spotify.Spotify", Resolve = PinnedLink("spotify-stable"), FileName = "SpotifySetup.exe", Detect = new[] { "^Spotify$" }, Icon = "spotify" },
                SpotX("spotx-new", Txt.SetupNameSpotXNew, @"^(?!1\.2\.13\.)", "-new_theme"),
                SpotX("spotx-old", Txt.SetupNameSpotXOld, @"^1\.2\.13\.", "-v", "1.2.13.661.ga588f749", "-confirm_spoti_recomended_over", "-block_update_on"),
            },
        },

        new("steam", "Steam", Launchers, Txt.SetupDescSteam) { Winget = "Valve.Steam", LicenseUrl = "https://store.steampowered.com/subscriber_agreement/", Detect = new[] { "^Steam$" } },
        new("epic", "Epic Games Launcher", Launchers, Txt.SetupDescEpic) { Winget = "EpicGames.EpicGamesLauncher", LicenseUrl = "https://epicgames.com/eula", Detect = new[] { "^Epic Games Launcher$" } },
        new("rare", "Rare", Launchers, Txt.SetupDescRare) { Winget = "Dummerle.Rare", LicenseUrl = "https://github.com/RareDevs/Rare/blob/HEAD/LICENSE", Detect = new[] { "^Rare( |$)" }, Unsigned = true },
        new("riot", "Riot Client", Launchers, Txt.SetupDescRiot) { Resolve = PinnedLink("riot"), FileName = "Install League of Legends.exe", Detect = new[] { "^Riot Client", "^League of Legends", "^VALORANT" } },
        new("gog", "GOG GALAXY", Launchers, Txt.SetupDescGog) { Winget = "GOG.Galaxy", Detect = new[] { "^GOG GALAXY" } },
        new("rockstar", "Rockstar Games Launcher", Launchers, Txt.SetupDescRockstar) { Winget = "RockstarGames.Launcher", Detect = new[] { "^Rockstar Games Launcher" } },
        new("ubisoft", "Ubisoft Connect", Launchers, Txt.SetupDescUbisoft) { Winget = "Ubisoft.Connect", Detect = new[] { "^Ubisoft Connect" } },
        new("ea", "EA app", Launchers, Txt.SetupDescEa) { Winget = "ElectronicArts.EADesktop", LicenseUrl = "https://tos.ea.com/legalapp/WEBTERMS/US/en/PC/", Detect = new[] { "^EA app$" } },
        new("battlenet", "Battle.net", Launchers, Txt.SetupDescBattlenet) { Winget = "Blizzard.BattleNet", Resolve = PinnedLink("battlenet"), FileName = "Battle.net-Setup.exe", Detect = new[] { "^Battle\\.net" } },

        new SetupApp("afterburner", "MSI Afterburner", Tools, Txt.SetupDescAfterburner) { Winget = "Guru3D.Afterburner", FileName = "MSIAfterburnerSetup.zip", ZipEntry = @"^MSIAfterburnerSetup.*\.exe$", Detect = new[] { "^MSI Afterburner" } }.Pinned(),
        new SetupApp("capframex", "CapFrameX", Tools, Txt.SetupDescCapframex) { Winget = "CXWorld.CapFrameX", FileName = "CapFrameX_installer.zip", ZipEntry = @"^CapFrameXBootstrapper\.exe$", Detect = new[] { "^CapFrameX" } }.Pinned(),
        new SetupApp("frameview", "NVIDIA FrameView", Tools, Txt.SetupDescFrameview) { Winget = "Nvidia.FrameView", FileName = "FrameViewSetup.exe", Detect = new[] { "^(NVIDIA )?FrameView" } }.Pinned(),
        new SetupApp("specialk", "Special K", Tools, Txt.SetupDescSpecialk) { Winget = "SpecialK.SpecialK", FileName = "SpecialK.exe", Detect = new[] { "^Special K" } }.Pinned(),
        new SetupApp("vlc", "VLC media player", Tools, Txt.SetupDescVlc) { Winget = "VideoLAN.VLC", FileName = "vlc-setup.exe", Detect = new[] { "^VLC media player" } }.Pinned(),
        new SetupApp("notepadplusplus", "Notepad++", Tools, Txt.SetupDescNotepadpp) { Winget = "Notepad++.Notepad++", FileName = "npp-installer.exe", Detect = new[] { @"^Notepad\+\+" } }.Pinned(),
        new("libreoffice", "LibreOffice", Tools, Txt.SetupDescLibreoffice) { Winget = "TheDocumentFoundation.LibreOffice", LicenseUrl = "https://www.libreoffice.org/licenses/", Detect = new[] { "^LibreOffice" } },
        new("vscode", "Visual Studio Code", Tools, Txt.SetupDescVscode) { Winget = "Microsoft.VisualStudioCode", LicenseUrl = "https://code.visualstudio.com/license", Detect = new[] { "^Microsoft Visual Studio Code" } },
        new("github-desktop", "GitHub Desktop", Tools, Txt.SetupDescGithubDesktop) { Winget = "GitHub.GitHubDesktop", LicenseUrl = "https://github.com/desktop/desktop/blob/HEAD/LICENSE", Detect = new[] { "^GitHub Desktop" } },
        new("git", "Git", Tools, Txt.SetupDescGit) { Winget = "Git.Git", LicenseUrl = "https://github.com/git-for-windows/build-extra/blob/HEAD/LICENSE.txt", Detect = new[] { "^Git$", "^Git version" } },
        new("voicemeeter-potato", "Voicemeeter Potato", Tools, Txt.SetupDescVoicemeeterPotato) { Winget = "VB-Audio.Voicemeeter.Potato", LicenseUrl = "https://www.vb-audio.com/Services/licensing.htm", Detect = new[] { "^Voicemeeter" } },
        new("ntlite", "NTLite", Tools, Txt.SetupDescNtlite) { Winget = "Nlitesoft.NTLite", LicenseUrl = "https://ntlite.com/eula/", Detect = new[] { "^NTLite" } },
        new("webview2", "Microsoft Edge WebView2 Runtime", Tools, Txt.SetupDescWebview2) { Winget = "Microsoft.EdgeWebView2Runtime", LicenseUrl = "https://www.microsoft.com/legal/terms-of-use", Detect = new[] { "^Microsoft Edge WebView2 Runtime$" }, Icon = "edge" },
        new("dotnet", ".NET Desktop Runtime", Tools, Txt.SetupDescDotnet)
        {
            Icon = "dotnet",
            Variants = new[]
            {
                new SetupApp("dotnet-8", ".NET 8 Desktop Runtime", Versions, Txt.SetupDescDotnet8) { FileName = "windowsdesktop-runtime-8-win-x64.exe", Detect = new[] { @"^Microsoft Windows Desktop Runtime - 8\." }, Arguments = new[] { "/install", "/quiet", "/norestart" }, Icon = "dotnet" }.Pinned(),
                new SetupApp("dotnet-9", ".NET 9 Desktop Runtime", Versions, Txt.SetupDescDotnet9) { Winget = "Microsoft.DotNet.DesktopRuntime.9", Detect = new[] { @"^Microsoft Windows Desktop Runtime - 9\." }, Icon = "dotnet" },
                new SetupApp("dotnet-latest", Txt.SetupNameDotnetLatest, Versions, Txt.SetupDescDotnetLatest) { Winget = "Microsoft.DotNet.DesktopRuntime.10", Detect = new[] { @"^Microsoft Windows Desktop Runtime - 1\d\." }, Icon = "dotnet" },
            },
        },
        new("anydesk", "AnyDesk", Tools, Txt.SetupDescAnydesk) { Winget = "AnyDesk.AnyDesk", Detect = new[] { "^AnyDesk" } },
        new SetupApp("pawnio", "PawnIO", Tools, Txt.SetupDescPawnio) { FileName = "PawnIO_setup.exe", Detect = new[] { "^PawnIO$" }, Publisher = "namazso.eu" }.Pinned(),
        new("warp", "Cloudflare WARP", Tools, Txt.SetupDescWarp) { Winget = "Cloudflare.Warp", LicenseUrl = "https://www.cloudflare.com/terms/", Detect = new[] { "^Cloudflare WARP", "^Cloudflare One Client" } },

        new("ghub", "Logitech G HUB", Peripherals, Txt.SetupDescGhub) { Winget = "Logitech.GHUB", Detect = new[] { "^Logitech G HUB" } },
        new SetupApp("logitech-omm", "Logitech Onboard Memory Manager", Peripherals, Txt.SetupDescLogitechOmm) { FileName = "OnboardMemoryManager.exe", Portable = true, Publisher = "Logitech Inc" }.Pinned(),
        new("synapse", "Razer Synapse", Peripherals, Txt.SetupDescSynapse) { Resolve = PinnedLink("synapse"), FileName = "RazerSynapseInstaller.exe", Detect = new[] { "^Razer Synapse" } },
        new("icue", "Corsair iCUE", Peripherals, Txt.SetupDescIcue) { Winget = "Corsair.iCUE.5", Detect = new[] { "iCUE" } },
        new("ngenuity", "HyperX NGENUITY", Peripherals, Txt.SetupDescNgenuity) { StoreUrl = "https://apps.microsoft.com/detail/9P1TBXR6QDCX" },
    };
    }

    /// <summary>The programs and their versions.</summary>
    public static IEnumerable<SetupApp> All => Apps.SelectMany(a => a.Variants.Prepend(a));

    public static SetupApp? Find(string id) => All.FirstOrDefault(a => a.Id == id);

    /// <summary>The "Programs and Features" entry that matches the program; null if not installed.</summary>
    public static InstalledProgram? Installed(SetupApp app, IEnumerable<InstalledProgram> programs) =>
        app.Detect.Length == 0 || (app.DetectFile is { } f && !File.Exists(Environment.ExpandEnvironmentVariables(f))) ? null
            : programs.FirstOrDefault(p => app.Detect.Any(d => Regex.IsMatch(p.Name, d, RegexOptions.IgnoreCase))
                                           && (app.DetectVersion is null || Regex.IsMatch(p.Version ?? "", app.DetectVersion)));

    // ---------- links and versions come from the download manifest ----------

    /// <summary>The installer and its newest version are the ones the download manifest pins (the link, SHA-256 and publisher): not resolved from GitHub or winget.</summary>
    static SetupApp Pinned(this SetupApp app) => app with { Resolve = PinnedLink(app.Id), Latest = PinnedVersion(app.Id) };

    /// <summary>
    /// <paramref name="available"/> is newer than <paramref name="installed"/>, comparing the numbers both have ("v1.7.2" vs "1.7.1.0",
    /// "131.0.6778.85-1.1" vs "131.0.6778.85" = same): installers often pad or drop the last parts, so only the shared ones count.
    /// </summary>
    public static bool IsNewer(string available, string installed)
    {
        long[] Parts(string v) => Regex.Matches(v, @"\d+").Select(m => long.TryParse(m.Value, out var n) ? n : 0).ToArray();
        var (a, b) = (Parts(available), Parts(installed));
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
            if (a[i] != b[i]) return a[i] > b[i];
        return false;
    }

    /// <summary>
    /// Newest version folder, comparing the numbers one by one ("158.0-1" &gt; "99.0.1.2"). Names that don't start with a
    /// number (".validation", "Beta", "M138...") are left out.
    /// </summary>
    internal static string? NewestVersion(IEnumerable<string> names) =>
        names.Where(n => n.Length > 0 && char.IsAsciiDigit(n[0])).MaxBy(n => Regex.Matches(n, @"\d+").Select(m => long.Parse(m.Value)).ToArray(), VersionParts);

    static readonly Comparer<long[]> VersionParts = Comparer<long[]>.Create((a, b) =>
    {
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
            if (a[i] != b[i]) return a[i].CompareTo(b[i]);
        return a.Length.CompareTo(b.Length);
    });

    /// <summary>
    /// The winget manifest's InstallerUrl: the x64 one; otherwise the neutral one or the first. A parser kept for the maintainer who pins a download
    /// (shortcut: the Toolbox itself no longer reads winget at run time; delete it with NewestVersion when nobody uses it).
    /// </summary>
    internal static string? InstallerUrl(string yaml)
    {
        string? arch = null, first = null;
        foreach (var raw in yaml.Split('\n'))
        {
            var line = raw.Trim().TrimStart('-').Trim();
            if (line.StartsWith("Architecture:", StringComparison.Ordinal)) arch = line["Architecture:".Length..].Trim();
            else if (line.StartsWith("InstallerUrl:", StringComparison.Ordinal))
            {
                var url = line["InstallerUrl:".Length..].Trim();
                if (arch is "x64" or "neutral") return url;
                first ??= url;
            }
        }
        return first;
    }
}
