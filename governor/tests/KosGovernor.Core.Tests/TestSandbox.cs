using System.Runtime.CompilerServices;
using KosToolbox.Core.Persistence;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Runs before the first test of the assembly: the ProgramData root (the governor's config and logs, the toolbox's folders it reaches) and the per-user data root
/// point at a temp folder for the whole test process, so no test can write the host's logs or config or prepare a folder under the real %ProgramData%\TheKOS.
/// </summary>
internal static class TestSandbox
{
    public static readonly string Root = Path.Combine(Path.GetTempPath(), "kos-govtests-sandbox-" + Guid.NewGuid().ToString("N"));
    public static readonly string TheKosRoot = Path.Combine(Root, "TheKOS");
    public static readonly string DataRoot = Path.Combine(Root, "data");

#pragma warning disable CA2255 // the whole point is that it runs before any test class touches a static
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Install()
    {
        KosToolbox.Core.Text.UiLanguage.SetForProcess(false); // English, whatever language this PC chose: the tests read English texts
        KosToolbox.Core.Tests.TestTokenOwner.Apply(); // the owner of what the tests make is the same on every PC (linked from the toolbox Core.Tests)
        Directory.CreateDirectory(Root);
        AppPaths.TheKosRoot = TheKosRoot;
        AppPaths.DataRoot = DataRoot;
        ConfigStore.Root = TheKosRoot;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(Root, true); } catch (IOException) { /* temp cleanup: left to the OS */ } };
    }
}
