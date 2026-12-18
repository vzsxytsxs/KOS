using System.Security;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Settings;
using Microsoft.Win32;
using Xunit;
using Xunit.Abstractions;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Each TrustedInstaller path for real through superUser, on this PC (as administrator; set KOS_TEST_SUPERUSER=1, and KOS_TEST_SUPERUSER_EXE when superUser64.exe
/// isn't in the Windows folder): a value and a key only TrustedInstaller may write, a service whose startup type the SCM refuses administrators, a scheduled task,
/// and a file and a folder in a folder only TrustedInstaller may write. Each reads before, applies, reads back and restores; whether an administrator alone was
/// refused is written to the output (this PC's own permissions decide that, not superUser).
/// </summary>
[Collection(nameof(TrustedInstallerSuperUserTests))]
public sealed class TrustedInstallerLiveTests(ITestOutputHelper output)
{
    const string Clsid = @"SOFTWARE\Classes\CLSID\{00021401-0000-0000-C000-000000000046}"; // TrustedInstaller's, administrators read only
    const string Service = "DoSvc";
    const string Task = @"\Microsoft\Windows\InstallService\RestoreDevice";
    static readonly string Servicing = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "servicing"); // TrustedInstaller's

    static bool On() => Environment.GetEnvironmentVariable("KOS_TEST_SUPERUSER") == "1";

    static IDisposable UseSuperUser()
    {
        var exe0 = TrustedInstaller.Exe;
        if (Environment.GetEnvironmentVariable("KOS_TEST_SUPERUSER_EXE") is { Length: > 0 } exe) TrustedInstaller.Exe = exe;
        Assert.True(TrustedInstaller.Available, TrustedInstaller.Problem ?? "not elevated");
        return new Restore(() => TrustedInstaller.Exe = exe0);
    }

    sealed class Restore(Action undo) : IDisposable { public void Dispose() => undo(); }

    [Fact]
    public void RegistryValueBinaryValueAndKey()
    {
        if (!On()) return;
        using var _ = UseSuperUser();
        var s = new RegistrySetting(Hive.LocalMachine, Clsid, "KosSuperUserProbe", RegistryValueKind.DWord);
        var sub = Clsid + @"\KosSuperUserProbe";
        string admin;
        try { using var k = Registry.LocalMachine.OpenSubKey(Clsid, writable: true); admin = "administrator can write it"; }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException) { admin = "administrator refused"; }
        output.WriteLine($"HKLM\\{Clsid}: {admin}; before: value={s.Read() ?? "(none)"}, key {sub}={(Registry.LocalMachine.OpenSubKey(sub) is null ? "absent" : "there")}");
        Assert.Null(s.Read());
        try
        {
            TrustedInstaller.RegWrite(s, "7");
            output.WriteLine($"after RegWrite: {s.Read()}");
            Assert.Equal("7", s.Read());
            TrustedInstaller.RegWriteBinary(sub, "Probe", [1, 2, 3]);
            using (var k = Registry.LocalMachine.OpenSubKey(sub)) Assert.Equal(new byte[] { 1, 2, 3 }, k?.GetValue("Probe") as byte[]);
            output.WriteLine("after RegWriteBinary: the key and its binary value are there");
        }
        finally
        {
            if (s.Read() is not null) TrustedInstaller.RegWrite(s, null);
            if (Registry.LocalMachine.OpenSubKey(sub) is { } k) { k.Dispose(); TrustedInstaller.RegDeleteKey(sub); }
        }
        output.WriteLine($"restored: value={s.Read() ?? "(none)"}, key={(Registry.LocalMachine.OpenSubKey(sub) is null ? "absent" : "there")}");
        Assert.Null(s.Read());
        Assert.Null(Registry.LocalMachine.OpenSubKey(sub));
    }

    [Fact]
    public void ServiceStartType()
    {
        if (!On()) return;
        using var _ = UseSuperUser();
        var before = TrustedInstaller.ServiceStart(Service);
        Assert.True(before is 2 or 3 or 4, $"{Service} Start={before}");
        var word = (int s) => s switch { 2 => "auto", 3 => "demand", _ => "disabled" };
        var sc = Path.Combine(Environment.SystemDirectory, "sc.exe");
        var asAdmin = ProcessRunner.Run(sc, $"config {Service} start= {word(before!.Value)}"); // the same type: changes nothing even when allowed
        output.WriteLine($"{Service} before: Start={before}; administrator alone (same type): exit {asAdmin.ExitCode}{(asAdmin.ExitCode == 5 ? " (refused)" : "")}");
        var other = before == 3 ? 4 : 3;
        try
        {
            Assert.True(TrustedInstaller.SetServiceStart(Service, other));
            output.WriteLine($"after SetServiceStart({other}): Start={TrustedInstaller.ServiceStart(Service)}");
        }
        finally
        {
            Assert.True(TrustedInstaller.SetServiceStart(Service, before.Value));
        }
        output.WriteLine($"restored: Start={TrustedInstaller.ServiceStart(Service)}");
        Assert.Equal(before, TrustedInstaller.ServiceStart(Service));
    }

    [Fact]
    public void ScheduledTask()
    {
        if (!On()) return;
        using var _ = UseSuperUser();
        var schtasks = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
        bool Enabled()
        {
            var r = ProcessRunner.Run(schtasks, $"/query /tn \"{Task}\" /xml");
            Assert.True(r.ExitCode == 0, r.Output);
            // The task's own Settings/Enabled (a trigger has an Enabled of its own); absent = enabled.
            var settings = System.Xml.Linq.XDocument.Parse(r.Output[r.Output.IndexOf('<')..]).Root!.Elements().Single(e => e.Name.LocalName == "Settings");
            return settings.Elements().FirstOrDefault(e => e.Name.LocalName == "Enabled")?.Value != "false";
        }
        var before = Enabled();
        var asAdmin = ProcessRunner.Run(schtasks, $"/change /tn \"{Task}\" {(before ? "/enable" : "/disable")}"); // the same state
        output.WriteLine($"{Task} before: enabled={before}; administrator alone (same state): exit {asAdmin.ExitCode}");
        try
        {
            Assert.True(TrustedInstaller.SetTaskEnabled(Task, !before, () => Enabled() == !before));
            output.WriteLine($"after SetTaskEnabled({!before}): enabled={Enabled()}");
        }
        finally
        {
            Assert.True(TrustedInstaller.SetTaskEnabled(Task, before, () => Enabled() == before));
        }
        output.WriteLine($"restored: enabled={Enabled()}");
        Assert.Equal(before, Enabled());
    }

    [Fact]
    public void FileAndFolderInAProtectedFolder()
    {
        if (!On()) return;
        using var _ = UseSuperUser();
        var file = Path.Combine(Servicing, "KosSuperUserProbe.txt");
        var folder = Path.Combine(Servicing, "KosSuperUserProbe");
        Assert.False(File.Exists(file) || Directory.Exists(folder), "a probe is left from an earlier run");
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        try
        {
            TrustedInstaller.Run(cmd, $"/d /c type nul > \"{file}\" && mkdir \"{folder}\" && type nul > \"{folder}\\a.txt\"", TimeSpan.FromSeconds(60));
            Assert.True(File.Exists(file) && File.Exists(Path.Combine(folder, "a.txt")));
            string admin;
            try { File.Delete(file); admin = File.Exists(file) ? "administrator delete did nothing" : "administrator deleted it"; }
            catch (UnauthorizedAccessException) { admin = "administrator refused"; }
            output.WriteLine($"{file} and {folder}\\a.txt made as TrustedInstaller; {admin}");
            TrustedInstaller.DeletePath(file, folder: false);
            TrustedInstaller.DeletePath(folder, folder: true);
        }
        finally
        {
            if (File.Exists(file) || Directory.Exists(folder))
                TrustedInstaller.Run(cmd, $"/d /c del /f /q \"{file}\" & rmdir /s /q \"{folder}\"", TimeSpan.FromSeconds(60));
        }
        output.WriteLine($"after DeletePath: file={File.Exists(file)}, folder={Directory.Exists(folder)}");
        Assert.False(File.Exists(file));
        Assert.False(Directory.Exists(folder));
    }
}
