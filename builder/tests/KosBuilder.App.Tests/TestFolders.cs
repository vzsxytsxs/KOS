using System.IO;
using System.Runtime.CompilerServices;
using KosBuilder.Core;

namespace KosBuilder.App.Tests;

/// <summary>The builder's admin-only folders (%ProgramData%\TheKOS\Builder) are never touched by tests: they use a temp folder.</summary>
static class TestFolders
{
    public static readonly string Root = Directory.CreateTempSubdirectory("kos-builder-folders-").FullName;

    [ModuleInitializer]
    internal static void Init()
    {
        KosToolbox.Core.Text.UiLanguage.SetForProcess(false); // English, whatever language this PC chose: the tests read English texts
        BuilderFolders.Prepare = name => Directory.CreateDirectory(Path.Combine(Root, name)).FullName;
    }
}
