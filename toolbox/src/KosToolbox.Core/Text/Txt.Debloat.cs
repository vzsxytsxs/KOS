namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public static string PageDebloat => L("Debloat", "Debloat");
    public static string PageDebloatSubtitle => L("Telemetry, ads and extras of the installed apps, read from each app on every visit.", "Telemetry, ads and extras of the installed apps, read from each app on every visit.");
    public static string DebloatIntro => L("Ticking a box runs that function right away; unticking undoes it, when it can be undone. App updates can bring things back: the boxes are read from the app every time. Hover a function to see what it does.", "Ticking a box runs that function right away; unticking undoes it, when it can be undone. App updates can bring things back: the boxes are read from the app every time. Hover a function to see what it does.");
    public static string DebloatPresets => L("Presets", "Presets");
    public static string DebloatFunctions => L("Functions", "Functions");
    public static string DebloatNoApps => L("None of the supported apps is installed: Discord, Spotify, Chrome, Brave, Firefox, LibreWolf, Thorium or OBS Studio.", "None of the supported apps is installed: Discord, Spotify, Chrome, Brave, Firefox, LibreWolf, Thorium or OBS Studio.");
    public static string DebloatApplying => L("Applying…", "Applying…");
    public static string DebloatUndoing => L("Undoing…", "Undoing…");
    public static string DebloatDone => L("Done.", "Done.");
    public static string DebloatConfirmed => L("Applied and confirmed.", "Applied and confirmed.");
    public static string DebloatUndone => L("Undone and confirmed.", "Undone and confirmed.");
    public static string DebloatNotConfirmed => L("The change ran, but reading it back doesn't show it applied.", "The change ran, but reading it back doesn't show it applied.");
    public static string DebloatClosesApp => L("Closes the app first.", "Closes the app first.");
    public static string DebloatHeader(string name, string? version) => string.IsNullOrWhiteSpace(version) ? name : $"{name} · {version}";
    public static string DebloatNotFound(string name) => L($"{name} wasn't found.", $"{name} wasn't found.");
    public static string DebloatOpenUnelevated => L("This option changes your own user's files, so it doesn't run as administrator. Close the toolbox and open it normally.", "This option changes your own user's files, so it doesn't run as administrator. Close the toolbox and open it normally.");
    public static string DebloatStillOpen(string name) => L($"{name} is still open. Close it and try again.", $"{name} is still open. Close it and try again.");
    public static string DebloatIsLink(string path) => L($"{path} is a link; it was left alone.", $"{path} is a link; it was left alone.");

    public static string DebloatLocales => L("Keep only the English language", "Keep only the English language");
    public static string DebloatLocalesInfo => L("Deletes the other language files from the app.", "Deletes the other language files from the app.");
    public static string DebloatAutostart => L("Don't start with Windows", "Don't start with Windows");

    // ---------- Discord ----------
    public static string DiscordRpc => L("Remove Rich Presence (RPC)", "Remove Rich Presence (RPC)");
    public static string DiscordRpcInfo => L("Deletes the discord_rpc module: games stop showing up as your activity.", "Deletes the discord_rpc module: games stop showing up as your activity.");
    public static string DiscordKrisp => L("Remove noise suppression (Krisp)", "Remove noise suppression (Krisp)");
    public static string DiscordKrispInfo => L("Deletes the discord_krisp module.", "Deletes the discord_krisp module.");
    public static string DiscordOverlay => L("Remove the in-game overlay", "Remove the in-game overlay");
    public static string DiscordOverlayInfo => L("Deletes the discord_overlay2, discord_desktop_overlay and discord_hook modules.", "Deletes the discord_overlay2, discord_desktop_overlay and discord_hook modules.");
    public static string DiscordModules => L("Remove other optional modules", "Remove other optional modules");
    public static string DiscordModulesInfo => L("Deletes cloud sync, dispatch, erlpack, game utils, media and spellcheck.", "Deletes cloud sync, dispatch, erlpack, game utils, media and spellcheck.");
    public static string DiscordFiles => L("Remove unused files", "Remove unused files");
    public static string DiscordFilesInfo => L("Deletes the update packages and logs, the game SDK, the crash reporter DLL and the Xbox network file.", "Deletes the update packages and logs, the game SDK, the crash reporter DLL and the Xbox network file.");
    public static string DiscordCache => L("Clear caches and logs", "Clear caches and logs");
    public static string DiscordCacheInfo => L("Deletes logs, crash reports and the caches in %AppData%. Discord rebuilds them.", "Deletes logs, crash reports and the caches in %AppData%. Discord rebuilds them.");
    public static string DiscordAutostartInfo => L("Removes the startup entry and turns off Open on startup in Discord's settings.", "Removes the startup entry and turns off Open on startup in Discord's settings.");
    public static string DiscordHwAccel => L("Turn off hardware acceleration", "Turn off hardware acceleration");
    public static string DiscordHwAccelInfo => L("Sets the option in settings.json; the other settings stay.", "Sets the option in settings.json; the other settings stay.");
    public static string DiscordOpenAsar => L("Install OpenAsar", "Install OpenAsar");
    public static string DiscordOpenAsarInfo => L("Replaces Discord's app.asar with OpenAsar (latest nightly from its GitHub), with its self-update off: running this again gets the newest. Undo brings the original back.", "Replaces Discord's app.asar with OpenAsar (latest nightly from its GitHub), with its self-update off: running this again gets the newest. Undo brings the original back.");
    public static string DiscordVencord => L("Install Vencord", "Install Vencord");
    public static string DiscordVencordInfo => L("Runs Vencord's own installer from its latest GitHub release.", "Runs Vencord's own installer from its latest GitHub release.");
    public static string DiscordShortcut => L("Desktop shortcut without the updater", "Desktop shortcut without the updater");
    public static string DiscordShortcutInfo => L("Creates a shortcut straight to Discord.exe, so opening it doesn't run the updater. It stops working when Discord updates to a new folder.", "Creates a shortcut straight to Discord.exe, so opening it doesn't run the updater. It stops working when Discord updates to a new folder.");
    public static string DiscordStartup => L("Debloat at startup, hidden", "Debloat at startup, hidden");
    public static string DiscordStartupInfo => L("At every sign-in, with no window: removes what a Discord update brought back (optional modules, unused files, caches, other languages, plus RPC, Krisp or the overlay if you removed them) and opens Discord minimized to the tray.", "At every sign-in, with no window: removes what a Discord update brought back (optional modules, unused files, caches, other languages, plus RPC, Krisp or the overlay if you removed them) and opens Discord minimized to the tray.");
    public static string DiscordStartupNeedsProgramFiles => L("This option runs the toolbox at every sign-in, so it needs the toolbox installed in Program Files.", "This option runs the toolbox at every sign-in, so it needs the toolbox installed in Program Files.");
    public static string DiscordPresetNoKrisp => L("Debloat, remove noise suppression", "Debloat, remove noise suppression");
    public static string DiscordPresetNoKrispInfo => L("Optional modules with Krisp, unused files, caches, autostart, English only, OpenAsar, hardware acceleration off and the desktop shortcut.", "Optional modules with Krisp, unused files, caches, autostart, English only, OpenAsar, hardware acceleration off and the desktop shortcut.");
    public static string DiscordPresetKeepKrisp => L("Debloat, keep noise suppression", "Debloat, keep noise suppression");
    public static string DiscordPresetKeepKrispInfo => L("Optional modules, unused files, caches, autostart, English only, OpenAsar, hardware acceleration off and the desktop shortcut. Krisp stays.", "Optional modules, unused files, caches, autostart, English only, OpenAsar, hardware acceleration off and the desktop shortcut. Krisp stays.");
    public static string DiscordClientModWarning => L("Modified Discord clients are against Discord's terms of service and a Discord update can undo them.", "Modified Discord clients are against Discord's terms of service and a Discord update can undo them.");
    public static string DiscordOpenAsarInvalid => L("The downloaded file isn't OpenAsar; Discord wasn't changed.", "The downloaded file isn't OpenAsar; Discord wasn't changed.");
    public static string DiscordNoStockAsar => L("The original app.asar wasn't saved here. Reinstall Discord to get it back.", "The original app.asar wasn't saved here. Reinstall Discord to get it back.");
    public static string DiscordSettingsUnreadable(string path, string error) => L($"{path} can't be read, so it wasn't changed: {error}", $"{path} can't be read, so it wasn't changed: {error}");
    public static string DiscordVencordFailed(int code, string output) => L($"Vencord's installer ended with code {code}: {output.Trim()}", $"Vencord's installer ended with code {code}: {output.Trim()}");

    // ---------- Spotify ----------
    public static string SpotifyUpdates => L("Block updates", "Block updates");
    public static string SpotifyUpdatesInfo => L("Empties the folder where Spotify downloads updates and denies access to it.", "Empties the folder where Spotify downloads updates and denies access to it.");
    public static string SpotifyUpdatesWarning => L("Spotify won't update anymore, including security fixes, until you undo this.", "Spotify won't update anymore, including security fixes, until you undo this.");
    public static string SpotifyAutostartInfo => L("Removes Spotify's startup entry.", "Removes Spotify's startup entry.");
    public static string SpotifyHelpers => L("Remove the migrator and startup task", "Remove the migrator and startup task");
    public static string SpotifyHelpersInfo => L("Deletes SpotifyMigrator.exe and SpotifyStartupTask.exe.", "Deletes SpotifyMigrator.exe and SpotifyStartupTask.exe.");
    public static string SpotifyRuntime => L("Remove unused runtime files", "Remove unused runtime files");
    public static string SpotifyRuntimeInfo => L("Deletes the crash reporter, the Direct3D and Vulkan runtime files and the extra resource packs.", "Deletes the crash reporter, the Direct3D and Vulkan runtime files and the extra resource packs.");

    // ---------- browsers ----------
    public static string BrowserUpdater => L("Remove the updater", "Remove the updater");
    public static string BrowserUpdaterInfo => L("Deletes the update services, scheduled tasks and folders.", "Deletes the update services, scheduled tasks and folders.");
    public static string BrowserUserUpdate => L("Remove the update folder of your user", "Remove the update folder of your user");
    public static string BrowserUserUpdateInfo => L(@"Deletes %LocalAppData%\BraveSoftware\Update.", @"Deletes %LocalAppData%\BraveSoftware\Update.");
    public static string BrowserFiles => L("Remove unused files", "Remove unused files");
    public static string BrowserFilesInfo => L("Deletes crash reporters, helpers and runtime files the browser doesn't need. A browser update brings them back.", "Deletes crash reporters, helpers and runtime files the browser doesn't need. A browser update brings them back.");
    public static string BrowserNoUpdatesWarning => L("The browser no longer updates by itself, including security fixes. Reinstall it to update.", "The browser no longer updates by itself, including security fixes. Reinstall it to update.");
    public static string PolicyDescription(string info, int count) => L($"{info} {count} {(count == 1 ? "policy" : "policies")}; takes effect when the browser restarts.", $"{info} {count} {(count == 1 ? "policy" : "policies")}; takes effect when the browser restarts.");
    public static string PolicyAi => L("Turn off AI features", "Turn off AI features");
    public static string PolicyAiInfo => L("Generative AI, writing help, Lens and AI chat.", "Generative AI, writing help, Lens and AI chat.");
    public static string PolicyTelemetry => L("Turn off telemetry and reporting", "Turn off telemetry and reporting");
    public static string PolicyTelemetryInfo => L("Usage reports, surveys, field trials and reporting to the cloud.", "Usage reports, surveys, field trials and reporting to the cloud.");
    public static string PolicyAds => L("Turn off ads, promotions and extras", "Turn off ads, promotions and extras");
    public static string PolicyAdsInfo => L("Privacy Sandbox, promotions, shopping, cast and the browser's own extras.", "Privacy Sandbox, promotions, shopping, cast and the browser's own extras.");
    public static string PolicyPerformance => L("Background and network behavior", "Background and network behavior");
    public static string PolicyPerformanceInfo => L("No running in the background or prediction; sets efficiency modes and DNS.", "No running in the background or prediction; sets efficiency modes and DNS.");
    public static string PolicyStartup => L("Search, home page and startup", "Search, home page and startup");
    public static string PolicyStartupInfo => L("Sets Google as the search engine and home page, and forces safe search.", "Sets Google as the search engine and home page, and forces safe search.");
    public static string PolicyPermissions => L("Site permission defaults", "Site permission defaults");
    public static string PolicyPermissionsInfo => L("Location, notifications, USB, Bluetooth and similar.", "Location, notifications, USB, Bluetooth and similar.");
    public static string PolicyExtensions => L("Extensions", "Extensions");
    public static string PolicyExtensionsInfo => L("Allows Manifest V2 and, in Chrome, force-installs uBlock Origin (with its settings), Return YouTube Dislike, Ruffle, I don't care about cookies, and the store ids dcmllfkiihingappljlkffafnlhdpbai and oobhedhmcdceknhbgjaeikeoaphaajlf. Force-installed extensions can't be removed by hand; Undo removes them.", "Allows Manifest V2 and, in Chrome, force-installs uBlock Origin (with its settings), Return YouTube Dislike, Ruffle, I don't care about cookies, and the store ids dcmllfkiihingappljlkffafnlhdpbai and oobhedhmcdceknhbgjaeikeoaphaajlf. Force-installed extensions can't be removed by hand; Undo removes them.");
    public static string PolicyUpdate => L("Update policies", "Update policies");
    public static string PolicyUpdateInfo => L("Limits Google Update and moves Chrome to the extended channel.", "Limits Google Update and moves Chrome to the extended channel.");
    public static string PolicySecurity => L("Turn off security protections", "Turn off security protections");
    public static string PolicySecurityInfo => L("Safe Browsing, password leak checks, download restrictions, HTTPS upgrades and sandbox hardening.", "Safe Browsing, password leak checks, download restrictions, HTTPS upgrades and sandbox hardening.");
    public static string PolicySecurityWarning => L("The browser no longer warns about dangerous sites and downloads, and its sandbox is weaker.", "The browser no longer warns about dangerous sites and downloads, and its sandbox is weaker.");
    public static string PolicyOther => L("Other browser behavior", "Other browser behavior");
    public static string PolicyOtherInfo => L("Guest mode, printing, spellcheck, the address bar and compatibility switches.", "Guest mode, printing, spellcheck, the address bar and compatibility switches.");

    // ---------- OBS ----------
    public static string ObsProfileTitle => L("Create a profile", "Create a profile");
    public static string ObsProfileInfo => L("Streaming and recording profile with replay buffer on F9. It becomes the active profile; the others stay. Closes OBS first.", "Streaming and recording profile with replay buffer on F9. It becomes the active profile; the others stay. Closes OBS first.");
    public static string ObsResolution => L("Resolution", "Resolution");
    public static string ObsFps => L("FPS", "FPS");
    public static string ObsEncoderLabel => L("Encoder", "Encoder");
    public static string ObsCreateProfile => L("Create profile", "Create profile");
    public static string ObsCustomFps => L("Custom", "Custom");
    public static string ObsEncoderNvenc => L("NVIDIA NVENC", "NVIDIA NVENC");
    public static string ObsEncoderAmf => L("AMD AMF", "AMD AMF");
    public static string ObsEncoderQsv => L("Intel Quick Sync", "Intel Quick Sync");
    public static string ObsInvalidProfile => L("That resolution or frame rate isn't valid. FPS must be a whole number from 1 to 1000.", "That resolution or frame rate isn't valid. FPS must be a whole number from 1 to 1000.");
    public static string ObsActiveProfile(string? name) => name is null ? "No active profile found." : $"Active profile: {name}";
    public static string ObsProfileCreated(string name) => L($"Profile {name} created and active.", $"Profile {name} created and active.");
    public static string ObsPrefs => L("Turn off auto-update and audio ducking", "Turn off auto-update and audio ducking");
    public static string ObsPrefsInfo => L("Sets both in OBS's global.ini.", "Sets both in OBS's global.ini.");
    public static string ObsScene => L("Create a scene collection with a mic noise gate", "Create a scene collection with a mic noise gate");
    public static string ObsSceneInfo => L("New collection named KOS with desktop audio and the mic with a noise gate. It becomes the active one; other collections stay.", "New collection named KOS with desktop audio and the mic with a noise gate. It becomes the active one; other collections stay.");
    public static string ObsTheme => L("Fluent Dark (Grey) theme", "Fluent Dark (Grey) theme");
    public static string ObsThemeInfo => L("Downloads the theme from the OBS forum into your OBS themes folder and selects it. Unticking goes back to OBS's default theme.", "Downloads the theme from the OBS forum into your OBS themes folder and selects it. Unticking goes back to OBS's default theme.");
    public static string ObsThemeInvalid => L("The download doesn't contain the theme; OBS wasn't changed.", "The download doesn't contain the theme; OBS wasn't changed.");
    public static string ObsReplay => L("Start with Windows with the replay buffer", "Start with Windows with the replay buffer");
    public static string ObsReplayInfo => L("OBS opens minimized to the tray with the replay buffer on.", "OBS opens minimized to the tray with the replay buffer on.");
}
