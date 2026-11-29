using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The image scripts must work on a Windows whose display language is not English (pt-BR is the target). Well-known accounts are
/// named by SID, devices by instance id. These tests read the files of the checkout, so a new English name in a script fails here
/// even though nothing can run on a pt-BR Windows in CI.
/// </summary>
public class ImageLanguageTests
{
    static string ImageRoot() => ImageImportTests.ImageRoot();

    static string Src(params string[] parts) => Path.Combine([ImageRoot(), "src", .. parts]);

    static IEnumerable<string> ScriptLines(string path) => File.ReadAllLines(path);

    /// <summary>The account and group names Windows translates ("Administradores", "Usuários", "SISTEMA" on pt-BR).</summary>
    static readonly Regex NamedAccountInAcl = new(
        @"\bicacls\b.*\s/(grant|deny|setowner)(:[rd])?\s+""?(Administrators|Users|SYSTEM|Everyone|Authenticated Users|TrustedInstaller)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [Fact]
    public void NoIcaclsLineNamesAWellKnownAccountByItsEnglishName()
    {
        // PrivacySexy Cleanup.bat is generated code that derives the localized names itself (from the SIDs); the rest must say *S-1-5-...
        var files = Directory.EnumerateFiles(Src(), "*", SearchOption.AllDirectories)
            .Where(f => new[] { ".cmd", ".bat", ".ps1" }.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Where(f => !Path.GetFileName(f).StartsWith("PrivacySexy", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.True(files.Count > 80, $"Expected the image's scripts, found {files.Count}.");
        var bad = new List<string>();
        foreach (var f in files)
        {
            var n = 0;
            foreach (var line in ScriptLines(f))
            {
                n++;
                if (NamedAccountInAcl.IsMatch(line)) bad.Add($"{Path.GetRelativePath(ImageRoot(), f)}:{n}: {line.Trim()}");
            }
        }
        Assert.True(bad.Count == 0, "A well-known account is named in English (use its SID, e.g. *S-1-5-32-544):\n" + string.Join("\n", bad));
    }

    // English device name (kept, it still matches on an English Windows) -> the instance id pattern read with Get-PnpDevice on an English Windows 11
    // (the audit's table). ACPI\PNP0200 and ACPI\PNP0800 are the standard ACPI ids of the DMA controller and the system speaker (not on the audit machine).
    static readonly (string Name, string Pattern)[] DeviceIds =
    [
        ("Microsoft Virtual Drive Enumerator", @"ROOT\VDRVROOT\*"),
        ("Microsoft Hyper-V Virtualization Infrastructure Driver", @"ROOT\VID\*"),
        ("Communications Port (COM1)", @"ACPI\PNP0501\0"), // the first serial port only (the audit machine's COM1 is ACPI\PNP0501\0)
        ("Direct memory access Controller", @"ACPI\PNP0200\*"),
        ("High Precision Event Timer", @"ACPI\PNP0103\*"),
        ("Remote Desktop Device Redirector Bus", @"ROOT\RDPBUS\*"),
        ("NDIS Virtual Network Adapter Enumerator", @"ROOT\NDISVIRTUALBUS\*"),
        ("UMBus Root Bus Enumerator", @"ROOT\UMBUS\*"),
        ("Programmable interrupt controller", @"ACPI\PNP0000\*"),
        ("Numeric data processor", @"ACPI\PNP0C04\*"),
        ("System Speaker", @"ACPI\PNP0800\*"),
        ("System Timer", @"ACPI\PNP0100\*"),
    ];

    [Fact]
    public void EveryDeviceWithAFixedInstanceIdIsAlsoDisabledByThatId()
    {
        var lines = ScriptLines(Src("Windows", "RunOnce.cmd")).Select(l => l.TrimEnd()).ToList();
        foreach (var (name, pattern) in DeviceIds)
        {
            var at = lines.IndexOf($"devmanview /disable \"{name}\"");
            Assert.True(at >= 0, $"the by-name line for '{name}' is gone (it still matches on an English Windows)");
            Assert.True(at + 1 < lines.Count && lines[at + 1] == $"devmanview /disable \"{pattern}\" /use_wildcard",
                $"'{name}' has no instance id line ({pattern}) right under it");
        }
    }

    [Fact]
    public void TheScriptsThatTurnADisabledDeviceBackOnDoItByIdToo()
    {
        // RunOnce disables these by id as well as by name; the scripts that enable them again (HyperV on, Fix VHD) must not stay English-name only
        var scripts = Directory.EnumerateFiles(Src("ProgramData", "TheKOS"), "*", SearchOption.AllDirectories)
            .Where(f => new[] { ".cmd", ".bat" }.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)).ToList();
        var found = new List<string>();
        foreach (var script in scripts)
        {
            var lines = ScriptLines(script).Select(l => l.TrimEnd()).ToList();
            for (var i = 0; i < lines.Count; i++)
                foreach (var (name, pattern) in DeviceIds)
                    if (lines[i].StartsWith($"devmanview /enable \"{name}\"", StringComparison.Ordinal))
                    {
                        found.Add($"{Path.GetFileName(script)}: {name}");
                        Assert.True(i + 1 < lines.Count && lines[i + 1].StartsWith($"devmanview /enable \"{pattern}\" /use_wildcard", StringComparison.Ordinal),
                            $"{Path.GetFileName(script)} enables '{name}' by name only (add the {pattern} line under it)");
                    }
        }
        Assert.Equal(3, found.Count); // HyperV: the infrastructure driver and the virtual drive enumerator; Fix VHD: the virtual drive enumerator
    }

    [Fact]
    public void EveryWildcardDeviceLineIsAnInstanceIdWithEnoughFixedCharacters()
    {
        var wild = ScriptLines(Src("Windows", "RunOnce.cmd")).Where(l => l.StartsWith("devmanview ", StringComparison.Ordinal) && l.Contains("/use_wildcard", StringComparison.Ordinal)).ToList();
        Assert.Equal(DeviceIds.Length, wild.Count);
        // ROOT\<enumerator>\* or ACPI\<id>\* (or the first instance, \0): never a bare "*" or a name; DevManView ignores a wildcard of fewer than 5 characters.
        var shape = new Regex(@"^devmanview /disable ""(ROOT|ACPI)\\[A-Z0-9_]{3,}\\(\*|0)"" /use_wildcard\s*$");
        Assert.All(wild, l => Assert.Matches(shape, l));
    }

    [Fact]
    public void TheSearchHostGrantUsesTheAdministratorsSid()
    {
        var line = ScriptLines(Src("Windows", "RunOnce.cmd")).Single(l => l.Contains("SearchHost.exe\" /grant", StringComparison.Ordinal));
        Assert.EndsWith("/grant *S-1-5-32-544:F", line.TrimEnd());
    }

    // ---- Static IP scripts: PowerShell objects instead of netsh text ("Endereco IP:", "Conectado" on pt-BR) ----

    static string StaticIp(string profile, string file) => Src("ProgramData", "TheKOS", "Setup", "4-Tweaking", "Network", profile, "Static IP", file);

    [Theory]
    [InlineData("Automatically Set Static IP.cmd")]
    [InlineData("Revert Static IP.cmd")]
    public void StaticIpScriptsReadTheAdapterThroughPowerShellAndTheTwoCopiesAreTheSame(string file)
    {
        var basic = File.ReadAllBytes(StaticIp("Basic", file));
        Assert.Equal(basic, File.ReadAllBytes(StaticIp("Advanced", file)));
        var text = System.Text.Encoding.ASCII.GetString(basic);
        Assert.Contains("Get-NetAdapter -Physical", text);
        foreach (var textMatch in new[] { "IP Address:", "Default Gateway:", "find \"Connected\"", "tokens=4", "show interface" })
            Assert.DoesNotContain(textMatch, text);
    }

    /// <summary>The for /f block of "Automatically Set Static IP.cmd" with its powershell command swapped for `type <file>`, then the four values printed.</summary>
    static string RunStaticIpParse(string psOutput)
    {
        var lines = File.ReadAllLines(StaticIp("Basic", "Automatically Set Static IP.cmd")).ToList();
        var start = lines.FindIndex(l => l.StartsWith("for /f \"tokens=1-4 delims=|\"", StringComparison.Ordinal));
        Assert.True(start >= 0, "the for /f block is gone");
        var block = lines.Skip(start).TakeWhile(l => l != ")").Append(")").ToList();
        var dir = Directory.CreateTempSubdirectory("kos-sip-").FullName;
        try
        {
            var data = Path.Combine(dir, "ps.txt");
            File.WriteAllText(data, psOutput + "\r\n");
            block[0] = Regex.Replace(block[0], @"\('powershell .*""'\) do \(", $"('type \"{data}\"') do (");
            Assert.Contains("type \"", block[0]);
            var bat = Path.Combine(dir, "t.cmd");
            File.WriteAllText(bat, "@echo off\r\n" + string.Join("\r\n", block) + "\r\necho name=[%DeviceName%] ip=[%LocalIP%] mask=[%DHCPSubnetMask%] gw=[%DHCPGateway%]\r\n");
            return Run("cmd.exe", "/c \"" + bat + "\"");
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void StaticIpValuesComeOutOfThePowerShellLineWithSpacesInTheAdapterName()
    {
        // SYNTHETIC output of the script's powershell command (what it prints for "Ethernet 2", and when there is no gateway)
        Assert.Equal("name=[Ethernet 2] ip=[10.0.0.5] mask=[255.255.255.0] gw=[10.0.0.1]", RunStaticIpParse("Ethernet 2|10.0.0.5|255.255.255.0|10.0.0.1"));
        Assert.Equal("name=[Wi-Fi] ip=[10.0.0.5] mask=[255.255.255.0] gw=[]", RunStaticIpParse("Wi-Fi|10.0.0.5|255.255.255.0|"));
    }

    static readonly string[] StaticIpScripts = ["Automatically Set Static IP.cmd", "Revert Static IP.cmd"];

    [Theory]
    [InlineData("Automatically Set Static IP.cmd")]
    [InlineData("Revert Static IP.cmd")]
    public void TheAdapterTheScriptsTakeIsTheLastOneThatIsUp(string file)
    {
        // the expression of the script, run against a SYNTHETIC Get-NetAdapter: 4 adapters, the 1st and 3rd up; the script has always taken the last one that is up
        var text = File.ReadAllText(StaticIp("Basic", file));
        var expr = Regex.Match(text, @"@\(Get-NetAdapter -Physical \| Where-Object Status -eq 'Up'\)\[-1\]").Value;
        Assert.NotEmpty(expr);
        string Eval(string fake) => Run("powershell.exe", "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(
            "function Get-NetAdapter { param([switch]$Physical) " + fake + " }; $x = " + expr + "; if ($x) { $x.Name } else { 'none' }")));
        Assert.Equal("Wi-Fi 3", Eval("'Ethernet 1,Up','Ethernet 2,Down','Wi-Fi 3,Up','Wi-Fi 4,Down' | ForEach-Object { $n, $s = $_ -split ','; [pscustomobject]@{ Name = $n; Status = $s } }"));
        Assert.Equal("Ethernet 1", Eval("[pscustomobject]@{ Name = 'Ethernet 1'; Status = 'Up' }")); // a single adapter is not an array
        Assert.Equal("none", Eval("[pscustomobject]@{ Name = 'Ethernet 1'; Status = 'Down' }"));
        Assert.Equal("none", Eval("return"));
    }

    /// <summary>The adapter lookup and the guard under it from "Revert Static IP.cmd", with the powershell lookup replaced by <paramref name="deviceName"/>, then "reached".</summary>
    static (int Exit, string Output) RunRevertGuard(string deviceName)
    {
        var lines = File.ReadAllLines(StaticIp("Basic", "Revert Static IP.cmd")).ToList();
        var start = lines.FindIndex(l => l.StartsWith("for /f \"delims=\" %%a in ('powershell", StringComparison.Ordinal));
        Assert.True(start >= 0, "the adapter lookup is gone");
        var end = lines.FindIndex(start, l => l == ")");
        Assert.True(end > start, "the guard block is gone");
        var block = lines.Skip(start).Take(end - start + 1).ToList();
        block[0] = $"set \"DeviceName={deviceName}\"";
        var dir = Directory.CreateTempSubdirectory("kos-rev-").FullName;
        try
        {
            var bat = Path.Combine(dir, "t.cmd");
            File.WriteAllText(bat, "@echo off\r\n" + string.Join("\r\n", block) + "\r\necho reached [%DeviceName%]\r\n");
            var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c \"" + bat + "\"") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = System.Diagnostics.Process.Start(psi)!;
            p.StandardInput.Close(); // the guard's pause must not wait for a key
            var o = p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
            Assert.True(p.WaitForExit(30_000));
            return (p.ExitCode, o);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void RevertStopsWithAMessageWhenNoAdapterIsFoundAndGoesOnWhenOneIs()
    {
        var none = RunRevertGuard("");
        Assert.Equal(1, none.Exit);
        Assert.Contains("No connected network adapter was found", none.Output);
        Assert.DoesNotContain("reached", none.Output);
        var some = RunRevertGuard("Ethernet 2");
        Assert.Equal(0, some.Exit);
        Assert.Contains("reached [Ethernet 2]", some.Output);
        Assert.DoesNotContain("No connected network adapter", some.Output);
    }

    [Fact]
    public void StaticIpMaskIsBuiltFromThePrefixLength()
    {
        var text = File.ReadAllText(StaticIp("Basic", "Automatically Set Static IP.cmd"));
        var expr = Regex.Match(text, @"\$m=\(0\.\.3 \|.*?\) -join '\.'").Value;
        Assert.NotEmpty(expr);
        var script = "foreach ($p in 0..32) { " + expr + "; \"$p=$m\" }";
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
        var got = Run("powershell.exe", "-NoProfile -NonInteractive -EncodedCommand " + encoded).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(33, got.Length);
        for (var p = 0; p <= 32; p++)
        {
            var mask = p == 0 ? 0u : 0xFFFFFFFFu << (32 - p);
            Assert.Equal($"{p}={mask >> 24}.{(mask >> 16) & 255}.{(mask >> 8) & 255}.{mask & 255}", got[p]);
        }
    }

    // ---- 40-boot-2023.ps1: the efisys_EX.bin language folder ----

    /// <summary>Runs the real build step against a throw-away "mounted boot.wim" and ISO folder (temp folders only); returns exit code, the efisys_ex.bin it put in the ISO (or null) and the output.</summary>
    static (int Exit, string? Copied, string Output) RunBootStep(params (string Folder, string Content)[] efisys)
    {
        var root = Directory.CreateTempSubdirectory("kos-boot-").FullName;
        try
        {
            var mount = Path.Combine(root, "mount"); var iso = Path.Combine(root, "iso");
            var boot = Path.Combine(mount, "Windows", "Boot");
            Directory.CreateDirectory(Path.Combine(boot, "EFI_EX")); Directory.CreateDirectory(Path.Combine(boot, "FONTS_EX")); Directory.CreateDirectory(Path.Combine(boot, "DVD_EX", "EFI"));
            File.WriteAllText(Path.Combine(boot, "EFI_EX", "bootmgfw_EX.efi"), "bootmgfw");
            File.WriteAllText(Path.Combine(boot, "FONTS_EX", "segoe_EX.ttf"), "font");
            foreach (var (folder, content) in efisys)
            {
                Directory.CreateDirectory(Path.Combine(boot, "DVD_EX", "EFI", folder));
                var file = Path.Combine(boot, "DVD_EX", "EFI", folder, "efisys_EX.bin");
                if (content == "<dir>") Directory.CreateDirectory(file); // a folder with the file's name is not the file
                else if (content.Length > 0) File.WriteAllText(file, content);
            }
            Directory.CreateDirectory(Path.Combine(iso, "efi", "boot")); Directory.CreateDirectory(Path.Combine(iso, "efi", "microsoft", "boot", "fonts"));
            var script = Path.Combine(ImageRoot(), "building", "steps", "boot", "40-boot-2023.ps1");
            var psi = new System.Diagnostics.ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{script}\" -Mount \"{mount}\" -Iso \"{iso}\"")
            { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = System.Diagnostics.Process.Start(psi)!;
            var o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            Assert.True(p.WaitForExit(60_000), "the step did not finish");
            var copied = Path.Combine(iso, "efi", "microsoft", "boot", "efisys_ex.bin");
            return (p.ExitCode, File.Exists(copied) ? File.ReadAllText(copied) : null, o);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void TheBootStepTakesEfisysFromEnUsAndOtherwiseFromTheFirstLanguageFolderThatHasIt()
    {
        // SYNTHETIC boot.wim trees: the folder name is in the content so the copy says where it came from
        Assert.Equal((0, "en-US"), Pick(RunBootStep(("en-US", "en-US"))));
        Assert.Equal((0, "en-US"), Pick(RunBootStep(("pt-BR", "pt-BR"), ("en-US", "en-US"))));
        Assert.Equal((0, "pt-BR"), Pick(RunBootStep(("pt-BR", "pt-BR"))));
        Assert.Equal((0, "de-DE"), Pick(RunBootStep(("pt-BR", "pt-BR"), ("de-DE", "de-DE"))));
        Assert.Equal((0, "pt-BR"), Pick(RunBootStep(("de-DE", ""), ("pt-BR", "pt-BR")))); // a language folder without the file is skipped
        Assert.Equal((0, "en-US"), Pick(RunBootStep(("en-US", "en-US"), ("de-DE", "de-DE"))));
        // an en-US folder that does not hold the file (or holds a folder named like it) is not "the en-US copy": the next language is used
        Assert.Equal((0, "pt-BR"), Pick(RunBootStep(("en-US", ""), ("pt-BR", "pt-BR"))));
        Assert.Equal((0, "pt-BR"), Pick(RunBootStep(("en-US", "<dir>"), ("pt-BR", "pt-BR"))));
        Assert.Equal((0, "pt-BR"), Pick(RunBootStep(("de-DE", "<dir>"), ("pt-BR", "pt-BR"))));
        static (int, string?) Pick((int Exit, string? Copied, string Output) r) => (r.Exit, r.Copied);
    }

    [Fact]
    public void TheBootStepFailsClearlyWhenNoLanguageFolderHasEfisys()
    {
        var r = RunBootStep(("de-DE", ""), ("pt-BR", ""));
        Assert.NotEqual(0, r.Exit);
        Assert.Null(r.Copied);
        Assert.Contains("no efisys_EX.bin", r.Output);
        Assert.Contains(@"DVD_EX\EFI", r.Output);
    }

    // ---- XHCI-IMOD-Interval.ps1: an xHCI controller is told by its PCI class code, not by the (translated) description ----

    static string XhciScript() => Src("ProgramData", "TheKOS", "bin", "3", "XHCI-IMOD-Interval.ps1");

    // Hardware + compatible ids joined with commas. The first two are the ids of the two xHCI controllers of the audit machine (read with
    // Get-PnpDeviceProperty on an English Windows 11); the others are SYNTHETIC ids of the controller classes that must not be written to.
    const string NvidiaXhci = @"PCI\VEN_10DE&DEV_1AEC&SUBSYS_139D10DE&REV_A1,PCI\VEN_10DE&DEV_1AEC&CC_0C0330,PCI\VEN_10DE&DEV_1AEC&CC_0C03,PCI\VEN_10DE&CC_0C0330,PCI\CC_0C0330,PCI\CC_0C03";
    const string IntelXhci = @"PCI\VEN_8086&DEV_A2AF&SUBSYS_7C311462&REV_00,PCI\VEN_8086&DEV_A2AF&CC_0C0330,PCI\VEN_8086&DEV_A2AF&CC_0C03,PCI\VEN_8086&CC_0C0330,PCI\CC_0C0330";
    const string Uhci = @"PCI\VEN_8086&DEV_2658&SUBSYS_00000000&REV_03,PCI\VEN_8086&DEV_2658&CC_0C0300,PCI\VEN_8086&DEV_2658&CC_0C03,PCI\CC_0C0300,PCI\CC_0C03";
    const string Ehci = @"PCI\VEN_8086&DEV_2668&CC_0C0320,PCI\VEN_8086&CC_0C0320,PCI\CC_0C0320,PCI\CC_0C03";

    [Fact]
    public void AnXhciControllerIsRecognisedByItsClassCodeWhateverItsNameSays()
    {
        var cases = new (string Ids, string Expected)[]
        {
            (NvidiaXhci, "yes"), (IntelXhci, "yes"),
            (@"PCI\CC_0C0330", "yes"), (@"PCI\VEN_1022&CC_0C0330", "yes"), (@"pci\ven_1022&cc_0c0330", "yes"),
            (Uhci, "no"), (Ehci, "no"), (@"PCI\VEN_8086&CC_0C0340", "no"), (@"PCI\VEN_8086&ACC_0C0330", "no"), (@"PCI\CC_0C03300", "no"),
            (@"USB\ROOT_HUB30", "no"), ("-", "no"),
        };
        var arg = string.Join(";", cases.Select(c => c.Ids));
        var got = Run("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{XhciScript()}\" -Mode XhciIds -Cases \"{arg}\"")
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(cases.Length, got.Length);
        for (var i = 0; i < cases.Length; i++) Assert.Equal($"{cases[i].Ids}={cases[i].Expected}", got[i]);
    }

    [Fact]
    public void TheXhciScriptStillChecksBeforeItWritesAndKeepsItsRwGate()
    {
        var script = File.ReadAllText(XhciScript());
        var gate = script.IndexOf("$xhci_controller.Name -notmatch 'xHCI|eXtensible' -and -not (Test-XhciClassCode $xhci_controller)", StringComparison.Ordinal);
        Assert.True(gate > 0, "the controller test must accept the class code as well as the old name match");
        Assert.True(gate < script.IndexOf("W32 $interrupter_address", StringComparison.Ordinal));
        // the early gates: not turned on / blocked driver / file problem all return before the controller loop
        var loop = script.IndexOf("foreach ($xhci_controller in", StringComparison.Ordinal);
        foreach (var early in new[] { "XhciImod -ne 1", "$blocked = RwBlocked", "$problem = RwFileProblem" })
            Assert.True(script.LastIndexOf(early, loop, StringComparison.Ordinal) > 0, early + " must stay before the controller loop");
    }

    // ---- takeown /d: the "Yes" letter is the one of the Windows language (S on pt-BR); `choice` prints it, e.g. "[S,N]?" ----

    /// <summary>What `choice` prints when it has no input, from this machine's own language (read-only call): "[Y,N]?" on English.</summary>
    internal static string RealYesLetter()
    {
        var o = Run("cmd.exe", "/c \"choice <nul 2>nul\"");
        var m = Regex.Match(o, @"^\[(\w),");
        return m.Success ? m.Groups[1].Value : "Y";
    }

    internal static string Run(string file, string args, string? stdin = null)
    {
        var psi = new System.Diagnostics.ProcessStartInfo(file, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        using var p = System.Diagnostics.Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
        Assert.True(p.WaitForExit(60_000), file + " did not finish");
        return o.TrimEnd('\r', '\n');
    }

    /// <summary>The value of the default (@=) or the IsolatedCommand of a section of TheKOS_reg.reg, unescaped like regedit does.</summary>
    internal static string RegCommand(string section, string name)
    {
        var lines = File.ReadAllLines(Src("ProgramData", "TheKOS", "bin", "2", "TheKOS_reg.reg"));
        var at = Array.IndexOf(lines, "[" + section + "]");
        Assert.True(at >= 0, section + " is missing");
        var prefix = name == "@" ? "@=\"" : "\"" + name + "\"=\"";
        var line = lines.Skip(at + 1).TakeWhile(l => !l.StartsWith('[')).Single(l => l.StartsWith(prefix, StringComparison.Ordinal));
        return line[prefix.Length..^1].Replace("\\\\", "\0").Replace("\\\"", "\"").Replace("\0", "\\");
    }

    /// <summary>The five lines of nvidia-debloat.cmd that derive KOS_YES, with the `for /f ... choice` line swapped for a stub when given.</summary>
    static string RunYesDerivation(string? stub)
    {
        var script = Src("ProgramData", "TheKOS", "Setup", "2-Install-Drivers", "Nvidia", "nvidia-debloat.cmd");
        var lines = File.ReadAllLines(script).ToList();
        var first = lines.FindIndex(l => l.StartsWith("set \"KOS_YES=Y\"", StringComparison.Ordinal));
        Assert.True(first >= 0, "the KOS_YES derivation is gone from nvidia-debloat.cmd");
        var block = lines.Skip(first).Take(4).ToList();
        Assert.Contains("choice.exe\" <nul 2>nul", block[2]);
        if (stub is not null) block[2] = stub;
        var dir = Directory.CreateTempSubdirectory("kos-yes-").FullName;
        try
        {
            var bat = Path.Combine(dir, "t.cmd");
            File.WriteAllText(bat, "@echo off\r\nsetlocal EnableExtensions\r\n" + string.Join("\r\n", block) + "\r\necho YES=%KOS_YES%\r\n");
            return Run("cmd.exe", "/c \"" + bat + "\"");
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void NvidiaDebloatTakesOwnershipWithTheLocalizedYesLetter()
    {
        var text = File.ReadAllText(Src("ProgramData", "TheKOS", "Setup", "2-Install-Drivers", "Nvidia", "nvidia-debloat.cmd"));
        Assert.DoesNotContain("/d Y", text);
        Assert.Contains("takeown /f \"%~1\" /r /d \"%KOS_YES%\"", text);
        // elevated: choice by its full path, in a cmd that does not run the user's AutoRun command (/d)
        Assert.Contains(@"%SystemRoot%\System32\cmd.exe /d /c """"%SystemRoot%\System32\choice.exe"" <nul 2>nul""", text);
        // SYNTHETIC `choice` answers (the real one is run last)
        Assert.Equal("YES=S", RunYesDerivation("set \"KOS_CH=[S,N]?\""));
        Assert.Equal("YES=J", RunYesDerivation("set \"KOS_CH=[J,N]?\""));
        Assert.Equal("YES=Y", RunYesDerivation("rem choice printed nothing"));
        Assert.Equal("YES=Y", RunYesDerivation("set \"KOS_CH=[\""));
        Assert.Equal("YES=Y", RunYesDerivation("set \"KOS_CH=something else\""));
        Assert.Equal("YES=" + RealYesLetter(), RunYesDerivation(null));
    }
}
