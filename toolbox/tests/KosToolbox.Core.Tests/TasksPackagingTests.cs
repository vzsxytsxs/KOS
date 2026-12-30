using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Tasks is a part of KOS Setup of its own, installed by default (Program Files\KOS\tasks, also in the image), asks for no elevation,
/// puts its shortcut in the Start menu and takes it back before its folder goes. It opens no process: that is what makes it safe beside
/// a game an anti-cheat protects. Read from the checkout.
/// </summary>
public class TasksPackagingTests
{
    static string Repo() => Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));
    static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Repo(), .. parts]));

    [Fact]
    public void KosSetupInstallsItByDefault_AndTakesItsShortcutBackBeforeTheFolderGoes()
    {
        var iss = Read("installer", "KOS-Setup.iss");
        Assert.Matches(@"(?m)^Name: ""tasks""; Description: ""[^""]+""; Types: default\r?$", iss);
        Assert.Contains("PartCount = 10;", iss);
        Assert.Contains("Parts[9] := 'tasks';", iss);
        Assert.Contains("'tasks': Result := 'KosTasks.exe';", iss);
        Assert.Contains("'tasks': Result := 'KosTasks.zip';", iss);
        Assert.Contains("(Part <> 'tasks');", iss); // a native program: it doesn't ask for the .NET runtime
        Assert.Contains("(Run(Tasks, '--register') <> 0)", iss);
        // the components are in the order of the parts: ticking a new part goes by its number
        var components = Regex.Matches(iss[iss.IndexOf("[Components]", StringComparison.Ordinal)..], @"(?m)^Name: ""(\w+)""; Description: ").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal("tasks", components[9]);

        var remove = iss[iss.IndexOf("procedure RemovePart(Part: String);", StringComparison.Ordinal)..];
        Assert.InRange(remove.IndexOf(@"Run(PartDir(Part) + '\KosTasks.exe', '--unregister')", StringComparison.Ordinal), 0, remove.IndexOf("DelTree(PartDir(Part)", StringComparison.Ordinal));
        var close = iss.IndexOf("/IM KosTasks.exe", StringComparison.Ordinal);
        var unregister = iss.IndexOf(@"Exec(Kos + '\tasks\KosTasks.exe', '--unregister'", StringComparison.Ordinal);
        var folder = iss.IndexOf(@"DelIf(Kos + '\tasks');", StringComparison.Ordinal);
        Assert.True(close > 0 && close < unregister && unregister < folder, $"close {close}, unregister {unregister}, folder {folder}");
    }

    [Fact]
    public void ItIsBuiltIntoItsOwnPart_AndTheReleaseAndTheImageTakeItFromThere()
    {
        var build = Read("shell", "build.cmd");
        Assert.Contains(@"copy /y ""%OUT%\KosTasks.exe"" ""%~dp0..\tasks\publish\win-x64\""", build);
        Assert.Contains(@"/MANIFESTINPUT:""%~dp0tasks\KosTasks.manifest""", build);
        Assert.Contains(@"<requestedExecutionLevel level=""asInvoker""", Read("shell", "tasks", "KosTasks.manifest"));
        Assert.Contains(@"Key = 'tasks'; Name = 'KOS Tasks'; Src = Join-Path $root 'tasks\publish\win-x64'; Zip = 'KosTasks.zip'", Read("installer", "build-release.ps1"));
        Assert.Contains(@"File = 'tasks\publish\win-x64\KosTasks.exe'", Read("scripts", "check-release-build.ps1"));
        Assert.Contains("tasks/publish/win-x64/", Read(".github", "workflows", "release.yml"));
        Assert.Contains("tasks = 'KosTasks.exe'", Read("image", "building", "kos-apps.ps1"));
        Assert.Contains("tasks = 'KosTasks.exe'", Read("image", "tests", "verify-iso.ps1"));
        var exe = build.Split('\n').Single(l => l.Contains(@"/Fe""%OUT%\KosTasks.exe"""));
        Assert.DoesNotContain("KOS_TASKS_EXPORTS", exe);
        foreach (var library in new[] { "ws2_32", "winhttp", "wininet", "urlmon" }) Assert.DoesNotContain(library, exe, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The app may run as administrator, and any program can post it a message: none of its own may carry a pointer it follows. Nor may a DLL
    /// it loads late come from the folder it is in (security review, round 1).</summary>
    [Fact]
    public void AMessageCarriesNoPointer_AndLateDllsComeFromSystem32()
    {
        var app = Read("shell", "tasks", "KosTasks.cpp").Replace("\r\n", "\n");
        foreach (var name in new[] { "WM_APP_SAMPLE", "WM_APP_FILE", "WM_APP_SHOW", "WM_APP_STARTUP", "WM_APP_SERVICES" })
        {
            var at = app.IndexOf($"case {name}:", StringComparison.Ordinal);
            Assert.True(at > 0, name);
            Assert.DoesNotContain("lParam", app[at..app.IndexOf("            case ", at + 5, StringComparison.Ordinal)]);
        }
        var main = app[app.IndexOf("int WINAPI wWinMain(", StringComparison.Ordinal)..];
        Assert.InRange(main.IndexOf("SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32);", StringComparison.Ordinal), 0, main.IndexOf("CoInitializeEx(", StringComparison.Ordinal));
        var same = main.IndexOf("if (SameProgram(pid))", StringComparison.Ordinal); // a stranger's window neither stops it nor gets the front
        Assert.InRange(same, 0, main.IndexOf("AllowSetForegroundWindow(pid);", StringComparison.Ordinal));
        Assert.InRange(same, 0, main.IndexOf("PostMessageW(open", StringComparison.Ordinal));
    }

    /// <summary>Before any action, the process must be the one that started then (a number is used again), and one Windows stops without is refused.</summary>
    [Fact]
    public void AnActionIsOnTheSameProcess_AndNeverEndsOneWindowsStopsWithout()
    {
        var actions = Read("shell", "tasks", "Actions.cpp").Replace("\r\n", "\n");
        Assert.Contains("== id.Created ? ERROR_SUCCESS : ErrorGone;", actions);
        foreach (var act in new[] { "DWORD End(", "DWORD Suspend(", "DWORD Read(", "DWORD SetPriority(", "DWORD SetAffinity(", "DWORD SetEfficient(" })
        {
            var at = actions.IndexOf(act, StringComparison.Ordinal);
            Assert.Contains("= Open(id, ", actions[at..actions.IndexOf("\n    }", at, StringComparison.Ordinal)]);
        }
        var end = actions[actions.IndexOf("DWORD End(", StringComparison.Ordinal)..];
        Assert.InRange(end.IndexOf("Harmless(process.It)) return error;", StringComparison.Ordinal), 0, end.IndexOf("TerminateProcess(", StringComparison.Ordinal));
        Assert.Contains("return !IsProcessCritical(process, &critical) || critical ? ErrorCritical : ERROR_SUCCESS;", actions);
    }

    /// <summary>As an administrator, what the user's own settings decide (the browser, the folder's program) is started by Explorer; and a tree is ended whole or not at all.</summary>
    [Fact]
    public void AnElevatedWindowStartsNothingThroughTheUsersSettings_AndATreeIsAllOrNothing()
    {
        var actions = Read("shell", "tasks", "Actions.cpp").Replace("\r\n", "\n");
        foreach (var open in new[] { "bool OpenAddress(", "bool OpenFolderOf(" }) Assert.Contains("    {\n        if (IsElevated()) return ", actions[actions.IndexOf(open, StringComparison.Ordinal)..][..200]);
        var pages = Read("shell", "tasks", "Pages.inl").Replace("\r\n", "\n");
        Assert.DoesNotContain("ShellExecute", pages);
        var tree = pages[pages.IndexOf("void EndTree(", StringComparison.Ordinal)..];
        Assert.InRange(tree.IndexOf("MayEnd(key)", StringComparison.Ordinal), 0, tree.IndexOf("EndAll(", StringComparison.Ordinal));
    }

    /// <summary>End task, Delete and the copy act on a row that is on screen, never on one a search or a closed app hides.</summary>
    [Fact]
    public void WhatIsActedOnIsOnScreen()
    {
        var pages = Read("shell", "tasks", "Pages.inl").Replace("\r\n", "\n");
        Assert.Contains("(OnDetails() ? g_details.RowOf(g_chosenId) : g_processes.RowOf(g_chosenId)) < 0) return nullptr;", pages);
        Assert.Contains("bool CanAct() { const Process* p = ChosenProcess();", pages);
        Assert.Contains("if (!CanAct()) break;\n                g_target = std::make_unique<Process>(*ChosenProcess());", Read("shell", "tasks", "KosTasks.cpp").Replace("\r\n", "\n"));
    }

    /// <summary>Minimized, the charts' readings go on (without the list); and a second the counters don't answer keeps the last one, for a card and a disk.</summary>
    [Fact]
    public void TheChartsHaveNoHole()
    {
        var sampler = Read("shell", "tasks", "Sampler.cpp");
        Assert.Contains("sample->Light = Minimized;", sampler);
        Assert.Contains("if (!sample->Light) ReadProcesses(*sample, opened);", sampler);
        var app = Read("shell", "tasks", "KosTasks.cpp").Replace("\r\n", "\n");
        Assert.DoesNotMatch("quiet_NaN|isnan", app);
        Assert.Contains("if (!s.Counted)\n            for (Resource& r : g_resourceList)", app);
        Assert.Contains("if (s.Counted) std::erase_if(g_resourceList", app);
    }

    /// <summary>What starts with Windows is read after the processes are on screen with their numbers.</summary>
    [Fact]
    public void StartupIsReadAfterTheProcesses()
    {
        var app = Read("shell", "tasks", "KosTasks.cpp").Replace("\r\n", "\n");
        var take = app[app.IndexOf("void TakeSample(", StringComparison.Ordinal)..];
        Assert.InRange(take.IndexOf("if (g_last->Measured && !g_measured) AskStartup();", StringComparison.Ordinal), take.IndexOf("ApplyProcesses(Still());", StringComparison.Ordinal), take.IndexOf("\n    }", StringComparison.Ordinal));
        Assert.Contains("if (page == Page::Startup && g_measured) AskStartup();", app);
        Assert.Equal(3, Regex.Matches(app, @"\bAskStartup\(\)").Count); // these two and its declaration
    }

    /// <summary>A reading asked for between two seconds (a window appeared) is for the list alone: the charts have one point a second. And
    /// what tells of the window runs in this process, never in another.</summary>
    [Fact]
    public void AnEarlyReadingIsNotAPointOfTheCharts_AndNothingGoesIntoAnotherProgram()
    {
        var app = Read("shell", "tasks", "KosTasks.cpp").Replace("\r\n", "\n");
        Assert.Contains("void MeasureAll(const Sample& s)\n    {\n        if (!s.Measured || s.Early) return;", app);
        Assert.Contains("sample->Early = woken == WAIT_OBJECT_0 + 1 && started < next;", Read("shell", "tasks", "Sampler.cpp"));
        Assert.All(app.Split('\n').Where(l => l.Contains("SetWinEventHook(")), l => Assert.Contains("WINEVENT_OUTOFCONTEXT", l));
        Assert.Contains("SetWinEventHook(", app);
        Assert.DoesNotContain("SetWindowsHookEx", app);
    }

    /// <summary>There is always a task manager to open: removing KOS Tasks gives the one before back, KOS Engine does when the file is gone, and a window that can't open leaves it to Windows' own.</summary>
    [Fact]
    public void InPlaceOfTheTaskManager_SomethingAlwaysOpens()
    {
        var main = Read("shell", "tasks", "KosTasks.cpp").Replace("\r\n", "\n");
        main = main[main.IndexOf("int WINAPI wWinMain(", StringComparison.Ordinal)..];
        Assert.Contains("ok = RestoreTaskManager(HKEY_LOCAL_MACHINE, exe); ok = Unregister(programs) && ok;", main);
        Assert.Contains("const auto failed = [&] { if (inPlace) OpenWindowsTaskManager(); return 1; };", main);
        Assert.Equal(3, Regex.Matches(main, @"return failed\(\);").Count); // COM, the window's classes, the window
        Assert.Contains("if (!g_opened) OpenWindowsTaskManager();", main); // a crash any time before the window is there
        Assert.InRange(main.IndexOf("SetCurrentDirectoryW(system);", StringComparison.Ordinal), 0, main.IndexOf("CoInitializeEx(", StringComparison.Ordinal)); // Run new task looks for nothing in another program's folder
        Assert.DoesNotContain("return 1;", main[main.IndexOf("const auto failed", StringComparison.Ordinal)..].Replace("OpenWindowsTaskManager(); return 1; };", ""));
        Assert.Contains("TaskManagerApp.Heal(Environment.TickCount64)", Read("governor", "src", "KosGovernor.Core", "Engine", "EngineHost.cs"));
        // started by a debugger, the one way Windows doesn't redirect: any other would come back here, without end
        var own = Read("shell", "tasks", "Actions.cpp").Replace("\r\n", "\n");
        own = own[own.IndexOf("bool OpenWindowsTaskManager(", StringComparison.Ordinal)..];
        own = own[..own.IndexOf("\n    }", StringComparison.Ordinal)];
        Assert.Contains("DEBUG_ONLY_THIS_PROCESS", own);
        Assert.DoesNotContain("ShellExecute", own);
    }

    /// <summary>A service's menu, its button and a command another program posts all ask the same question first.</summary>
    [Fact]
    public void AServiceIsOnlyChangedWhenItMayBe()
    {
        var pages = Read("shell", "tasks", "Pages.inl").Replace("\r\n", "\n");
        Assert.Contains("g_page != Page::Services || !MayService(*s, id)) return;", pages);
        Assert.Equal(1, Regex.Matches(Read("shell", "tasks", "Pages.inl") + Read("shell", "tasks", "KosTasks.cpp"), @"\bChangeService\(").Count);
    }

    /// <summary>The network events are listened to only while the list is on screen, and nobody's address is read from them.</summary>
    [Fact]
    public void TheNetworkIsListenedToOnlyWhileItIsShown()
    {
        Assert.Contains("else if (Listening) { Net.Listen(false); Listening = false; }", Read("shell", "tasks", "Sampler.cpp"));
        Assert.DoesNotMatch(@"\b(daddr|saddr|sockaddr)\b", Read("shell", "tasks", "Traffic.cpp"));
    }

    /// <summary>What is shown comes from the system's own tables. Only an action the user asks for opens another process, and all of them are in one file.</summary>
    [Fact]
    public void OnlyAnActionOpensAProcess()
    {
        Assert.Single(Regex.Matches(Read("shell", "tasks", "Actions.cpp"), @"\bOpenProcess\("));
        foreach (var file in Directory.GetFiles(Path.Combine(Repo(), "shell", "tasks")).Where(f => Path.GetExtension(f) is ".cpp" or ".h" or ".inl" && Path.GetFileName(f) != "Actions.cpp"))
            Assert.DoesNotMatch(@"\b(Nt|Zw)?(OpenProcess|OpenThread|OpenProcessToken|ReadProcessMemory|WriteProcessMemory|TerminateProcess|SuspendProcess|CreateToolhelp32Snapshot|GetProcessImageFileNameW?|QueryFullProcessImageNameW?)\b", File.ReadAllText(file));
    }
}
