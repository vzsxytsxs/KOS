using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Start turns Windows' own Start menu off, and only KOS Engine starts KOS Start: KOS Setup gives Windows' menu back before it takes the
/// engine or its sign-in task away, and before it turns or removes anything else, so a failure leaves nothing half done. Read from the checkout.
/// </summary>
public class InstallerWindowsStartTests
{
    static string Iss() => File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), "..", "installer", "KOS-Setup.iss"));

    /// <summary>The body of a Pascal procedure or function, up to the next one.</summary>
    static string Body(string iss, string header)
    {
        var start = iss.IndexOf(header, StringComparison.Ordinal);
        Assert.True(start >= 0, header);
        var next = new[] { "\nprocedure ", "\nfunction " }.Select(h => iss.IndexOf(h, start + header.Length, StringComparison.Ordinal)).Where(i => i > 0).DefaultIfEmpty(iss.Length).Min();
        return iss[start..next];
    }

    static int At(string body, string text)
    {
        var i = body.IndexOf(text, StringComparison.Ordinal);
        Assert.True(i >= 0, text);
        return i;
    }

    [Fact]
    public void Setup_GivesWindowsStartBack_BeforeTheEngineOrItsSignInTaskGo_AndBeforeAnythingIsTurnedOffOrRemoved()
    {
        var body = Body(Iss(), "procedure InstallParts;");
        var restore = At(body, "and not RestoreWindowsStart then");
        // Both ways the engine stops starting KOS Start: the engine unticked, or kept without its sign-in task.
        Assert.Contains("(IsInstalled('engine') and not WizardIsComponentSelected('engine')) or (WizardIsComponentSelected('engine') and not WizardIsTaskSelected('signin'))",
            body[..restore]);
        Assert.True(restore < At(body, "CloseKos;"), "before the KOS apps (KOS Start with them) are closed");
        Assert.True(restore < At(body, "--setup firewall-off"), "before KOS Firewall is turned off");
        Assert.True(restore < At(body, "RemovePart(Part)"), "before any part is removed");
        var signInOff = 0;
        while ((signInOff = body.IndexOf("--setup sign-in off", signInOff + 1, StringComparison.Ordinal)) > 0)
            Assert.True(restore < signInOff, "before every sign-in off");
    }

    [Fact]
    public void Uninstall_GivesWindowsStartBack_BeforeKosFirewallIsTurnedOff()
    {
        var body = Body(Iss(), "function InitializeUninstall: Boolean;");
        Assert.True(At(body, "if not RestoreWindowsStart then") < At(body, "--setup firewall-off"));
        // Turned off in the Toolbox, which the uninstall removes: back too, after the part that may stop it.
        Assert.True(At(body, "if not RestoreWindowsStart then") < At(body, "RestoreNotifications;"));
        Assert.Contains(@"ShellExperienceHost_cw5n1h2txyewy\ShellExperienceHost')", Body(Iss(), "procedure RestoreNotifications;"));
        Assert.Contains("if Part = 'toolbox' then RestoreNotifications;", Body(Iss(), "procedure InstallParts;")); // the Toolbox alone taken away
    }

    [Fact]
    public void TheRenameRunsWindowsPowerShellByItsFullPath()
    {
        var body = Body(Iss(), "function RenameBack(Base, What: String): Boolean;");
        Assert.Contains(@"ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe')", body);
        Assert.DoesNotContain("/SW:0 powershell.exe", body);
    }

    [Fact]
    public void WindowsQuickSettingsComeBackToo_EvenWhenOpenShellIsTheMenu()
    {
        var body = Body(Iss(), "function RestoreWindowsStart: Boolean;");
        Assert.True(At(body, @"Result := RenameBack(ExpandConstant('{sys}\ShellHost')") < At(body, "Open-Shell"), "before the way out for Open-Shell");
        Assert.Contains("StartMenuExperienceHost'), 'Windows'' Start menu') then Result := False;", body);
    }

    /// <summary>KOS Engine leaves KosClip.exe open when it stops, so nothing else would end it: it would keep the clipboard and Win+V after an uninstall.</summary>
    [Fact]
    public void SetupAndUninstall_EndTheClipboardHistory()
    {
        var close = Body(Iss(), "procedure CloseKos;");
        Assert.True(At(close, "StopEngine;") < At(close, "'/IM KosClip.exe'"), "after the engine, which would start it again");
        Assert.True(At(close, "'/IM KosClip.exe'") < At(close, "'/F /IM KosClip.exe'"));
        var uninstall = Body(Iss(), "procedure CurUninstallStepChanged(");
        Assert.True(At(uninstall, "StopEngine;") < At(uninstall, "/IM KosClip.exe"));
        Assert.True(At(uninstall, "/IM KosClip.exe") < At(uninstall, "\\engine'"), "before its folder goes");
    }
}
