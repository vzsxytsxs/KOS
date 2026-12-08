using System.Diagnostics;
using System.Reflection;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.Update;

public enum UpdateStatus { UpToDate, Available, Rejected, Failed }

/// <summary>The outcome of an update check: nothing is believed unless the manifest's signature was valid.</summary>
public sealed record UpdateResult(UpdateStatus Status, ReleaseManifest? Release, string Message);

/// <summary>
/// Looks for a newer KOS release: downloads kos-release.ini and its <c>.issig</c> from the release source, verifies the signature with the KOS release
/// key (embedded in the Toolbox), parses the manifest strictly and compares its version with the installed release (written by KOS Setup). It
/// installs nothing: <see cref="UpdateInstaller"/> does that, only after the user's click. Two small downloads from the release source are the
/// only network use (docs/network.md); the user's PC is not described to the server beyond the request itself.
/// </summary>
public static class UpdateChecker
{
    public const string Repo = "vzsxytsxs/KOS";
    public const string ManifestName = "kos-release.ini";
    public const string DefaultSource = "https://github.com/" + Repo + "/releases/latest/download/";
    const int MaxSignatureBytes = 4096;
    /// <summary>How long the two small downloads may take together.</summary>
    internal static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);
    /// <summary>Today, for the manifest's expiry (KOS Setup compares the same local date); a seam for tests.</summary>
    internal static Func<DateOnly> Today { get; set; } = () => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>The place the release is read from: the project's latest GitHub release. Only a test build (<c>KOS_TESTUPDATE</c>) reads another, from the KOS_UPDATE_SOURCE variable.</summary>
    public static string Source
    {
        get
        {
#if KOS_TESTUPDATE
            if (Environment.GetEnvironmentVariable("KOS_UPDATE_SOURCE") is { Length: > 0 } test) return test.EndsWith('/') ? test : test + "/";
#endif
            return DefaultSource;
        }
    }

    /// <summary>True when links of this scheme may be used for the release source: https always, http only in a test build.</summary>
    internal static bool SchemeAllowed(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps
#if KOS_TESTUPDATE
            || u.Scheme == Uri.UriSchemeHttp
#endif
            );

    /// <summary>The release key(s) this Toolbox trusts: the embedded copy of installer\kos-release.ispublickey. Tests replace it with a test key; nothing in the product does.</summary>
    internal static Func<IReadOnlyList<IssigPublicKey>> TrustedKeys { get; set; } = () =>
    {
        using var stream = typeof(UpdateChecker).Assembly.GetManifestResourceStream("kos-release.ispublickey")
            ?? throw new InvalidOperationException("The KOS release key is not embedded in this build.");
        using var reader = new StreamReader(stream, System.Text.Encoding.ASCII);
        return [IssigPublicKey.Parse(reader.ReadToEnd())];
    };

    /// <summary>The release KOS Setup recorded as installed (HKLM\SOFTWARE\KOS\Installer\Release), or null when KOS was not installed by KOS Setup.</summary>
    public static string? InstalledRelease()
    {
        try
        {
            using var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\KOS\Installer");
            return key?.GetValue("Release") as string is { Length: > 0 } v ? v : null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Warn($"Update check: the installed release couldn't be read: {ex.Message}");
            return null;
        }
    }

    /// <summary>One small file, read in chunks and refused past its limit (the server's length is not trusted).</summary>
    internal static async Task<byte[]> GetLimitedAsync(HttpClient http, string url, int max, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > max) throw new IOException("The file is larger than allowed.");
        using var buffer = new MemoryStream();
        await using var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var chunk = new byte[8192];
        int n;
        while ((n = await body.ReadAsync(chunk, ct).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + n > max) throw new IOException("The file is larger than allowed.");
            buffer.Write(chunk, 0, n);
        }
        return buffer.ToArray();
    }

    /// <summary>
    /// Reads, verifies and parses the signed manifest at <paramref name="source"/>, then compares it with <paramref name="installed"/>.
    /// A manifest with a bad signature, from another key, for another file, past its expiry date, or that does not parse is <see cref="UpdateStatus.Rejected"/> and no
    /// part of it is used. An older or equal release is up to date (a replayed old manifest never offers a downgrade).
    /// </summary>
    public static async Task<UpdateResult> CheckAsync(HttpClient http, string source, IReadOnlyList<IssigPublicKey> keys, string? installed, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(installed)) return new(UpdateStatus.Failed, null, Txt.UpdateNotInstalledBySetup);
        if (!SchemeAllowed(source)) return new(UpdateStatus.Failed, null, Txt.UpdateSourceNotHttps);
        byte[] ini, sig;
        // A server that stops answering must not leave the check (or the elevated job) waiting: the shared client has no timeout of its own.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Timeout);
        try
        {
            ini = await GetLimitedAsync(http, source + ManifestName, ReleaseManifest.MaxBytes, limit.Token).ConfigureAwait(false);
            sig = await GetLimitedAsync(http, source + ManifestName + ".issig", MaxSignatureBytes, limit.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            return new(UpdateStatus.Failed, null, Txt.UpdateCouldNotRead(ex is OperationCanceledException ? "no answer in time" : ex.Message));
        }
        string text;
        try { text = new System.Text.UTF8Encoding(false, throwOnInvalidBytes: true).GetString(sig); }
        catch (ArgumentException) { return new(UpdateStatus.Rejected, null, Txt.UpdateRejected("the signature file is not text")); }
        var verdict = IssigSignature.Verify(ini, ManifestName, text, keys);
        if (verdict != IssigResult.Valid) return new(UpdateStatus.Rejected, null, Txt.UpdateRejected(Why(verdict)));
        ReleaseManifest release;
        try { release = ReleaseManifest.Parse(ini); }
        catch (FormatException ex) { return new(UpdateStatus.Rejected, null, Txt.UpdateRejected(ex.Message)); }
        if (release.Expires < Today()) return new(UpdateStatus.Rejected, null, Txt.UpdateRejected(Txt.UpdateExpired(release.Expires.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture))));
        return ReleaseManifest.IsNewer(release.Version, installed)
            ? new(UpdateStatus.Available, release, Txt.UpdateAvailable(release.Version, installed))
            : new(UpdateStatus.UpToDate, release, Txt.UpdateUpToDate(installed));
    }

    static string Why(IssigResult r) => r switch
    {
        IssigResult.BadFormat => "the signature isn't in the expected format",
        IssigResult.WrongFile => "the signature is for another file",
        IssigResult.KeyNotAllowed => "it was signed with a key KOS doesn't trust",
        IssigResult.ContentDiffers => "the manifest isn't the file that was signed",
        _ => "the signature doesn't verify",
    };

    /// <summary>The check as the Toolbox runs it: the embedded key, the real source, the release KOS Setup installed.</summary>
    public static Task<UpdateResult> CheckNowAsync(CancellationToken ct) => CheckAsync(Downloader.Http, Source, TrustedKeys(), InstalledRelease(), ct);
}
