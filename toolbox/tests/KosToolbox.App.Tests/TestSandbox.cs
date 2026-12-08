using System.IO;
using System.Runtime.CompilerServices;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;

namespace KosToolbox.App.Tests;

/// <summary>
/// Runs before the first test of the assembly (module initializer): the ProgramData root (and so the Toolbox log and the Governor config
/// folder), the per-user data root and the "wake KOS Engine" signal point at a temp folder / a counter for the whole test process, so no test class
/// (in the collection or not, mutated production code or not) can write the real Toolbox log, prepare the real Governor folder or signal a live
/// engine on the host. Classes that need their own folders still set them and restore them to these values.
/// </summary>
internal static class TestSandbox
{
    public static readonly string Root = Path.Combine(Path.GetTempPath(), "kos-apptests-sandbox-" + Guid.NewGuid().ToString("N"));
    public static readonly string TheKosRoot = Path.Combine(Root, "TheKOS");
    public static readonly string DataRoot = Path.Combine(Root, "data");

    static int _wakes;
    /// <summary>How many times the code under test asked to wake KOS Engine (nothing was signalled).</summary>
    public static int WakeCalls => Volatile.Read(ref _wakes);
    public static readonly Action Waker = () => Interlocked.Increment(ref _wakes);

#pragma warning disable CA2255 // the whole point is that it runs before any test class touches a static
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Install()
    {
        KosToolbox.Core.Text.UiLanguage.SetForProcess(false); // English, whatever language this PC chose: the tests read English texts
        KosToolbox.Core.Tests.TestTokenOwner.Apply(); // the owner of what the tests make is the same on every PC (linked from Core.Tests)
        Directory.CreateDirectory(Root);
        AppPaths.TheKosRoot = TheKosRoot;
        AppPaths.DataRoot = DataRoot;
        GovernorFanCurve.Waker = Waker;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(Root, true); } catch (IOException) { /* temp cleanup: left to the OS */ } };
    }
}
