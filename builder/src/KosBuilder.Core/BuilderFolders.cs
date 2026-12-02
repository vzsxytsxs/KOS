using KosToolbox.Core.Persistence;

namespace KosBuilder.Core;

/// <summary>
/// Where KOS Builder (always administrator) keeps what it checks and then uses: %ProgramData%\TheKOS\Builder\work (the engine's result
/// files) and \media (catalogs and ESDs). Admin-only folders made by <see cref="AdminFolder"/> (born protected, links and foreign owners
/// refused): a standard user's program can't swap a file between its check and its use, or plant a link the elevated writes would follow.
/// </summary>
public static class BuilderFolders
{
    /// <summary>The folder for a name, created protected; tests replace it with a temp folder.</summary>
    internal static Func<string, string> Prepare { get; set; } = name =>
    {
        var builder = Path.Combine(AppPaths.TheKosRoot, "Builder");
        AdminFolder.Prepare(AppPaths.TheKosRoot, builder);
        var dir = Path.Combine(builder, name);
        AdminFolder.Prepare(AppPaths.TheKosRoot, dir);
        return dir;
    };

    public static string Work => Prepare("work");
    public static string Media => Prepare("media");

    /// <summary>A new result file name in the work folder.</summary>
    internal static string ResultFile(string what) => Path.Combine(Work, $"{what}-{Guid.NewGuid():N}.json");
}
