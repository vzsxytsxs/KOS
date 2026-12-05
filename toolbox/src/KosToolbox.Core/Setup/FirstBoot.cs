using KosToolbox.Core.Persistence;

namespace KosToolbox.Core.Setup;

/// <summary>
/// The programs the first-boot assistant may install: the game runtimes and the browsers of the Install page, each pinned in the download manifest.
/// The assistant sends their ids to one elevated job (<see cref="Execution.ElevatedJob.FirstBootApps"/>), which downloads each one through the same
/// path as the Install page (pinned link, SHA-256, the publisher's signature on what runs) and runs it silently where the vendor supports it.
/// The unelevated side confirms each one by reading "Programs and Features" back.
/// </summary>
public static class FirstBoot
{
    /// <summary>The browsers the assistant offers (none is preselected), in the Install page's order.</summary>
    public static readonly IReadOnlyList<string> Browsers = new[] { "firefox", "brave", "librewolf" };

    /// <summary>The runtimes: every Visual C++ runtime of the Install page's card and the DirectX June 2010 runtime (the image used to install all of them).</summary>
    public static IReadOnlyList<string> Runtimes =>
        (SetupCatalog.Find("vcredist")?.Variants.Select(v => v.Id) ?? []).Append("directx-jun2010").ToList();

    /// <summary>Silent switches of the browser installers that support them (Mozilla's full installer and LibreWolf's take /S); Brave's opens its own window.</summary>
    static readonly Dictionary<string, string[]> Silent = new() { ["firefox"] = ["/S"], ["librewolf"] = ["/S"] };

    public static string[] ArgumentsOf(SetupApp app) => Silent.TryGetValue(app.Id, out var a) ? a : app.Arguments;

    /// <summary>A program the assistant may install: one of <see cref="Browsers"/> or <see cref="Runtimes"/>, pinned in the manifest.</summary>
    public static SetupApp? Allowed(string id) =>
        (Browsers.Contains(id) || Runtimes.Contains(id)) && SetupCatalog.Find(id) is { UnavailableReason: null, Variants.Length: 0 } app ? app : null;

    /// <summary>Elevated side: every id must be allowed, once; at most every runtime plus one browser.</summary>
    public static void Validate(IReadOnlyList<string> ids)
    {
        if (ids.Count == 0 || ids.Count > Runtimes.Count + 1) throw new InvalidOperationException($"The first-boot assistant sent {ids.Count} programs.");
        if (ids.Distinct().Count() != ids.Count) throw new InvalidOperationException("The first-boot assistant sent a program twice.");
        if (ids.Count(Browsers.Contains) > 1) throw new InvalidOperationException("The first-boot assistant installs one browser at most.");
        foreach (var id in ids)
            if (Allowed(id) is null) throw new InvalidOperationException($"The first-boot assistant can't install {id}.");
    }

    /// <summary>
    /// Elevated: each program in turn (download, check, install, delete the installer). A failure is logged and the next one still runs;
    /// the result says only whether every installer ran: what is installed is read back by the unelevated side.
    /// </summary>
    public static async Task<int> ExecuteAsync(IReadOnlyList<string> ids, CancellationToken ct)
    {
        Validate(ids);
        var failed = 0;
        foreach (var id in ids)
        {
            var app = Allowed(id)!;
            string? file = null, target = null;
            try
            {
                var entry = DownloadManifest.Require(id);
                (file, _) = await Downloader.DownloadPinnedAsync(entry, app.FileName, Downloader.EnsureFolder(), new Progress<DownloadProgress>(), ct).ConfigureAwait(false);
                target = Installer.Guard(Installer.Prepare(app, file));
                Installer.CheckPin(app, target);
                if (Installer.Signer(app, target) is null) throw new InvalidDataException($"{app.Name}: the installer isn't signed by {Installer.RequiredPublisher(app, out _)}; not run.");
                var code = app.ThenRun is not null ? await Installer.RunExtractedAsync(app, target, ct).ConfigureAwait(false)
                    : await Installer.RunAsync(target, ArgumentsOf(app), portable: false, ct).ConfigureAwait(false);
                Log.Info($"[elevated] First boot: {app.Name} installer exit code {code}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed++;
                Log.Error($"[elevated] First boot: {app.Name} wasn't installed", ex);
            }
            finally
            {
                if (target is not null && target != file) Installer.Discard(target);
                if (file is not null)
                    try { Installer.Delete(file, target); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"First boot: couldn't delete {file}: {ex.Message}"); }
            }
        }
        return failed == 0 ? Execution.ElevatedJob.ExitOk : Execution.ElevatedJob.ExitPartial;
    }
}
