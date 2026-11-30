using System.Reflection;
using System.Text.Json;

namespace KosBuilder.Core;

/// <summary>A Windows build KOS was verified on (data\validated-windows-builds.json, embedded).</summary>
public sealed record ValidatedBuild(int Build, string Name, string Verified, string Evidence);

/// <summary>The version gate: a build not in the list is built only after a typed confirmation (the builder asks; this only answers).</summary>
public static class WindowsBuilds
{
    static readonly Lazy<IReadOnlyList<ValidatedBuild>> Embedded = new(() =>
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("validated-windows-builds.json")
            ?? throw new InvalidOperationException("validated-windows-builds.json is not embedded.");
        using var r = new StreamReader(s);
        return Parse(r.ReadToEnd());
    });

    public static IReadOnlyList<ValidatedBuild> Validated => Embedded.Value;

    internal static IReadOnlyList<ValidatedBuild> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("builds").EnumerateArray().Select(b => new ValidatedBuild(
            b.GetProperty("build").GetInt32(), b.GetProperty("name").GetString() ?? "",
            b.GetProperty("verified").GetString() ?? "", b.GetProperty("evidence").GetString() ?? "")).ToList();
    }

    /// <summary>
    /// The validated entry for a build as the engine reports it ("26300.9457": build and update), matched on the build number:
    /// monthly updates of a verified build are the same Windows. Null when the build is not in the list or can't be read.
    /// </summary>
    public static ValidatedBuild? Find(string? build, IReadOnlyList<ValidatedBuild>? list = null)
    {
        if (string.IsNullOrWhiteSpace(build)) return null;
        var major = build.Split('.')[0];
        if (!int.TryParse(major, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number)) return null;
        return (list ?? Validated).FirstOrDefault(v => v.Build == number);
    }
}
