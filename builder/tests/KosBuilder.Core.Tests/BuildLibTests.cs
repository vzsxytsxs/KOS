using KosBuilder.Core;

namespace KosBuilder.Core.Tests;

/// <summary>
/// L2: image\building\build-lib.ps1 in a real Windows PowerShell, on files in a temp folder: native commands that can't end the build
/// through stderr, the stage marks, and the state a stopped build is resumed from. No image is mounted; the DISM mount id is faked.
/// </summary>
public class BuildLibTests : IDisposable
{
    static readonly Engine Engine = Engine.Find(AppContext.BaseDirectory, _ => "the test checkout") ?? throw new InvalidOperationException("image\\building not found.");
    readonly string _root = Directory.CreateTempSubdirectory("kos-lib-").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    string Lib => Path.Combine(Engine.Folder, "build-lib.ps1");
    string StateFile => Path.Combine(_root, "state.json");
    string IsoDir => Path.Combine(_root, "base");

    /// <summary>Runs a script that has build-lib.ps1 loaded, a fake mount id ($env:FAKE_MOUNT) and the base folder's paths.</summary>
    async Task<string> Run(string body)
    {
        var file = Path.Combine(_root, $"t-{Guid.NewGuid():N}.ps1");
        File.WriteAllText(file, $$"""
            $ErrorActionPreference = 'Stop'
            . '{{Lib}}'
            $script:MountIdReader = { param($d) $env:FAKE_MOUNT }
            $IsoDir = '{{IsoDir}}'; $MountDir = '{{_root}}\mount'; $OutIso = '{{_root}}\out.iso'; $script:StateFile = '{{StateFile}}'
            {{body}}
            """);
        var r = await new PowerShellRunner().RunAsync(file, [], null, TimeSpan.FromMinutes(2), default);
        return $"exit={r.ExitCode}\n{r.Output}";
    }

    /// <summary>Removes a test key from this PC's HKCU without following any registry link in it (a link left by a failed run is
    /// deleted itself) and fails when anything is left: these tests must leave the host's registry as they found it.</summary>
    async Task DeleteHostKey(string key)
    {
        var o = await Run($$"""
            Initialize-KosRegWriter
            $p = $true; try { [KosRegWriter]::Privileges($true) } catch { $p = $false }
            try { [void][KosRegWriter]::DeleteTree($false, '{{key}}') } finally { if ($p) { [KosRegWriter]::Privileges($false) } }
            "left=$([KosRegWriter]::LinkState($false, '{{key}}'))"
            """);
        if (!o.Contains("left=-1")) throw new InvalidOperationException($"HKCU\\{key} was left on this PC: {o}");
    }

    void FakeBase()
    {
        Directory.CreateDirectory(Path.Combine(IsoDir, "sources"));
        File.WriteAllText(Path.Combine(IsoDir, @"sources\install.wim"), "wim");
        File.WriteAllText(Path.Combine(IsoDir, @"sources\boot.wim"), "boot");
    }

    [Fact]
    public async Task StderrOfANativeCommandDoesNotEndARedirectedBuild()
    {
        // As build.ps1 under "*> file": oscdimg's progress on stderr ended the build with an empty ERROR before this.
        var log = Path.Combine(_root, "out.txt");
        var o = await Run($$"""
            & { $c = Invoke-Native cmd.exe @('/c', 'echo progress 1>&2 & echo normal & exit 3'); "code=$c" } *> '{{log}}'
            'reached the end'
            """);
        Assert.Contains("reached the end", o);
        Assert.StartsWith("exit=0", o);
        var text = File.ReadAllText(log);
        Assert.Contains("progress", text);
        Assert.Contains("normal", text);
        Assert.Contains("code=3", text); // the exit code comes back; the caller decides
    }

    [Fact]
    public void TheEngineCallsDismRegAndOscdimgOnlyThroughInvokeNative()
    {
        // A direct call ends a redirected build on the first stderr line (the oscdimg failure); build-lib.ps1 itself is the one place allowed.
        // The Dism function (no .exe) already goes through Invoke-Native; dism.exe / reg.exe by name, a bare "reg load", or "& $Oscdimg" don't.
        var direct = new System.Text.RegularExpressions.Regex(@"\b(dism|reg|oscdimg)\.exe\b|&\s*\$Oscdimg\b|(^|[\s;{(|])reg\s+(load|unload|add|delete|import|query)\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // What runs during a build: build.ps1 and every step it loads (Generate-KosExpected.ps1 parses scripts as text and calls nothing).
        var files = Directory.GetFiles(Path.Combine(Engine.Folder, "steps"), "*.ps1", SearchOption.AllDirectories)
            .Concat([Engine.BuildScript, Engine.EsdToBaseScript, Engine.PrepareBaseScript, Engine.PreflightScript]).ToList();
        Assert.True(files.Count > 10, string.Join(", ", files));
        var bad = new List<string>();
        foreach (var f in files)
        {
            var lines = File.ReadAllLines(f);
            for (var i = 0; i < lines.Length; i++)
            {
                var code = lines[i].TrimStart();
                if (code.StartsWith('#')) continue;
                // A path in a string is not a call ($Oscdimg = '...\oscdimg.exe'); "& '<path>'" runs whatever the string names, so it is one.
                if (System.Text.RegularExpressions.Regex.IsMatch(code, @"&\s*['""]") && !code.Contains("Invoke-Native")) { bad.Add($"{Path.GetFileName(f)}:{i + 1}: {code}"); continue; }
                code = System.Text.RegularExpressions.Regex.Replace(code, "'[^']*'", "''");
                // The Dism function and Invoke-Native's own callers name the exe as an argument, not as a command.
                if (direct.IsMatch(code) && !code.Contains("Invoke-Native")) bad.Add($"{Path.GetFileName(f)}:{i + 1}: {code}");
            }
        }
        Assert.True(bad.Count == 0, "Direct native calls: " + string.Join(" | ", bad));
    }

    static bool Elevated => new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent())
        .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);

    [Fact]
    public async Task ALinkAnywhereAboveAFolderIsRefused()
    {
        // A junction (no administrator needed to make one) in the middle of the path: the elevated write would follow it.
        var target = Directory.CreateDirectory(Path.Combine(_root, "elsewhere")).FullName;
        var link = Path.Combine(_root, "link");
        var mk = await KosToolbox.Core.Execution.ProcessRunner.RunAsync("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"");
        Assert.True(Directory.Exists(link), mk.Output);
        var o = await Run($$"""
            try { Assert-NoLinkInPath '{{link}}\a\b'; 'PASSED' } catch { "refused: $($_.Exception.Message)" }
            try { Assert-NoLinkInPath '{{_root}}\plain\a'; 'plain ok' } catch { "plain refused: $($_.Exception.Message)" }
            """);
        Assert.Contains("refused:", o);
        Assert.Contains("is a link", o);
        Assert.DoesNotContain("PASSED", o);
        Assert.Contains("plain ok", o);
        Directory.Delete(link);
    }

    [Fact]
    public async Task AProtectedFolderIsOwnedByAdministratorsWithoutInheritedRights()
    {
        var dir = Path.Combine(_root, "protected");
        var o = await Run($$"""
            try { New-ProtectedFolder '{{dir}}'; 'MADE' } catch { "failed: $($_.Exception.Message)" }
            """);
        if (!Elevated) { Assert.Contains("failed:", o); return; } // a standard user can't give the folder to Administrators
        Assert.Contains("MADE", o);
        var acl = new DirectoryInfo(dir).GetAccessControl();
        Assert.Equal("S-1-5-32-544", acl.GetOwner(typeof(System.Security.Principal.SecurityIdentifier))!.Value);
        Assert.True(acl.AreAccessRulesProtected);
        var rules = acl.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).Cast<System.Security.AccessControl.FileSystemAccessRule>().ToList();
        Assert.All(rules, r => Assert.False(r.IsInherited));
        // Users may read and run, never write.
        Assert.DoesNotContain(rules, r => r.IdentityReference.Value == "S-1-5-32-545" && (r.FileSystemRights & System.Security.AccessControl.FileSystemRights.Write) != 0);
        Assert.Contains(rules, r => r.IdentityReference.Value == "S-1-5-18" && r.FileSystemRights.HasFlag(System.Security.AccessControl.FileSystemRights.FullControl));
    }

    [Fact]
    public async Task AProtectedFolderIsNeverMadeFromOneThatAlreadyExists()
    {
        var dir = Directory.CreateDirectory(Path.Combine(_root, "there")).FullName;
        var o = await Run($"try {{ New-ProtectedFolder '{dir}'; 'MADE' }} catch {{ \"refused: $($_.Exception.Message)\" }}");
        Assert.Contains("already exists", o);
        Assert.DoesNotContain("MADE", o);
    }

    /// <summary>A standard user can't create as Administrators, so the tests below stop early there. CI must never be that run.</summary>
    static void AssertNotCi() => Assert.NotEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));

    [Fact]
    public async Task WhatTheBuildCreatesIsOwnedByAdministratorsWhateverTheSessionsDefaultOwnerWas()
    {
        // ISO 20261212b: the build ran in a session whose default owner was the user's own account, and everything it copied or wrote
        // carried that account into the image. Here that session is made on purpose first (the control), then the build's own call.
        Directory.CreateDirectory(Path.Combine(_root, @"src\ProgramData\TheKOS"));
        File.WriteAllText(Path.Combine(_root, @"src\ProgramData\TheKOS\a.txt"), "x");
        var key = @"Software\KosTest-" + Guid.NewGuid().ToString("N");
        try
        {
            var o = await Run($$"""
                $sid = [Security.Principal.SecurityIdentifier]
                function Owner($p) { $a = Get-Acl -LiteralPath $p; "$($a.GetOwner($sid).Value)/$($a.GetGroup($sid).Value)" }
                function KeyOwner($p) { $k = Get-Item -LiteralPath $p; $a = $k.GetAccessControl('Owner, Group'); $k.Close(); "$($a.GetOwner($sid).Value)/$($a.GetGroup($sid).Value)" }
                $me = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
                try { Set-BuildOwner } catch { "failed: $($_.Exception.Message)"; return }
                [KosTokenOwner]::Set($me, $me)
                foreach ($when in 'before', 'after') {
                    if ($when -eq 'after') { Set-BuildOwner }
                    # as 10-copy-src (a child process), a cmd step and a registry write of this process
                    robocopy '{{_root}}\src' "{{_root}}\$when" /E /B /R:0 /W:0 /NFL /NDL /NP /NJH /NJS | Out-Null
                    cmd.exe /c "mkdir `"{{_root}}\$when\by-cmd`""
                    New-Item "HKCU:\{{key}}\$when" -Force | Out-Null
                    $owners = @((Owner "{{_root}}\$when\ProgramData\TheKOS"), (Owner "{{_root}}\$when\ProgramData\TheKOS\a.txt"), (Owner "{{_root}}\$when\by-cmd"), (KeyOwner "HKCU:\{{key}}\$when"))
                    "$when=$(($owners | ForEach-Object { $_.Replace($me, 'me') }) -join ',')"
                }
                """);
            if (!Elevated) { Assert.Contains("failed:", o); AssertNotCi(); return; } // a standard user can't create as Administrators: the build stops there
            // owner/primary group of each; the control first: that session really gives the account
            Assert.Contains("before=me/me,me/me,me/me,me/me", o);
            Assert.Contains("after=S-1-5-32-544/S-1-5-32-544,S-1-5-32-544/S-1-5-32-544,S-1-5-32-544/S-1-5-32-544,S-1-5-32-544/S-1-5-32-544", o);
        }
        finally { await DeleteHostKey(key); }
    }

    [Fact]
    public async Task AnImageThatNamesAnAccountIsFoundAndNeverSaved()
    {
        // image\tests\image-owners.ps1, which the build runs before it saves the image and check-release-iso.ps1 runs on the ISO: two small
        // "images" made as the build makes one, the first in the session of ISO 20261212b, the second after the build's own call
        Directory.CreateDirectory(Path.Combine(_root, @"src\ProgramData\TheKOS\bin"));
        File.WriteAllText(Path.Combine(_root, @"src\ProgramData\TheKOS\bin\a.txt"), "x");
        Directory.CreateDirectory(Path.Combine(_root, @"src\Windows\Web"));
        File.WriteAllText(Path.Combine(_root, @"src\Windows\Web\img0.jpg"), "x");
        // what data\image\registry.json is to the real build: the keys it writes in the SOFTWARE hive (the other hives are not looked at)
        File.WriteAllText(Path.Combine(_root, "registry.json"), """
            [ { "hive": "SOFTWARE", "key": "Microsoft\\Made\\ByTheBuild", "name": "V", "type": "dword", "value": 1 },
              { "hive": "SOFTWARE", "key": "Microsoft\\NotInThisImage", "name": "V", "type": "dword", "value": 1 },
              { "hive": "DEFAULTUSER", "key": "Software\\Other", "name": "V", "type": "dword", "value": 1 } ]
            """);
        var key = @"Software\KosTest-" + Guid.NewGuid().ToString("N");
        try
        {
            var o = await Run($$"""
                . (Join-Path (Split-Path '{{Lib}}') '..\tests\image-owners.ps1')
                $me = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
                try { Set-BuildOwner } catch { "failed: $($_.Exception.Message)"; return }
                # A key under HKCU that only SYSTEM may read (a new security object each time: one that was applied once applies nothing again).
                function Close-Key([string]$sub) {
                    $acl = New-Object Security.AccessControl.RegistrySecurity
                    $acl.SetAccessRuleProtection($true, $false)
                    $acl.AddAccessRule((New-Object Security.AccessControl.RegistryAccessRule((New-Object Security.Principal.SecurityIdentifier 'S-1-5-18'), 'ReadKey', 'Allow')))
                    $rk = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($sub); $rk.SetAccessControl($acl); $rk.Close()
                }
                # no inherited rights: the temp folder's own permissions name this user
                New-ProtectedFolder '{{_root}}\images'
                foreach ($case in 'account', 'administrators') {
                    if ($case -eq 'account') { [KosTokenOwner]::Set($me, $me) } else { Set-BuildOwner }
                    $img = "{{_root}}\images\$case"
                    cmd.exe /c "mkdir `"$img\Program Files\KOS\engine`" & mkdir `"$img\Windows`""
                    Set-Content -LiteralPath "$img\Windows\co.pow" -Value 'x'
                    robocopy '{{_root}}\src' $img /E /B /R:0 /W:0 /NFL /NDL /NP /NJH /NJS | Out-Null
                    $hive = "HKCU:\{{key}}\$case"
                    New-Item $hive -Force | Out-Null
                    $acl = New-Object Security.AccessControl.RegistrySecurity
                    $acl.SetAccessRuleProtection($true, $false)
                    foreach ($s in 'S-1-5-18', 'S-1-5-32-544') { $acl.AddAccessRule((New-Object Security.AccessControl.RegistryAccessRule((New-Object Security.Principal.SecurityIdentifier $s), 'FullControl', 'ContainerInherit', 'None', 'Allow'))) }
                    $rk = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey("{{key}}\$case", 'ReadWriteSubTree', 'ChangePermissions'); $rk.SetAccessControl($acl); $rk.Close()
                    New-Item "$hive\TheKOS\Sub" -Force | Out-Null
                    New-Item "$hive\Policies\Microsoft\Windows" -Force | Out-Null
                    New-Item "$hive\Microsoft\Made\ByTheBuild" -Force | Out-Null
                    # as Windows' own keys in an offline hive: Administrators can't open it (only SYSTEM may read), and the check goes on
                    Close-Key "{{key}}\$case\Policies\Locked"
                    try { [void](Get-Item -LiteralPath "$hive\Policies\Locked" -ErrorAction Stop); "[$case] locked=opened" } catch { "[$case] locked=refused" }
                    $found = @(Find-ImageOwners -Root $img -Src '{{_root}}\src' -Software $hive -RegistryJson '{{_root}}\registry.json')
                    "[$case] count=$($found.Count)"
                    $found | ForEach-Object { "[$case] $($_ -replace [regex]::Escape($me), 'ME')" }
                    try { Assert-ImageOwners $img $hive; "[$case] build: saved" } catch { "[$case] build: refused, $(($_.Exception.Message -split "`n")[0])" }
                }
                Set-BuildOwner
                # owned by Administrators, but a permission still names the account (what CREATOR OWNER became when the account made the folder)
                & icacls.exe "{{_root}}\images\administrators\Program Files\KOS" /grant "*${me}:(OI)(CI)F" | Out-Null
                Find-ImageOwners -Root '{{_root}}\images\administrators' | ForEach-Object { "[grant] $($_ -replace [regex]::Escape($me), 'ME')" }
                & icacls.exe "{{_root}}\images\administrators\Program Files\KOS" /remove "*${me}" | Out-Null
                # a link in a KOS folder and one where src copies to: findings, never read (their permissions would be their target's) or entered
                cmd.exe /c "mklink /J `"{{_root}}\images\administrators\ProgramData\TheKOS\link`" `"{{_root}}\images\account\ProgramData`"" | Out-Null
                cmd.exe /c "rmdir /s /q `"{{_root}}\images\administrators\Windows\Web`" & mklink /J `"{{_root}}\images\administrators\Windows\Web`" `"{{_root}}\images\account\Windows\Web`"" | Out-Null
                Find-ImageOwners -Root '{{_root}}\images\administrators' -Src '{{_root}}\src' | ForEach-Object { "[link] $($_ -replace [regex]::Escape($me), 'ME')" }
                cmd.exe /c "rmdir `"{{_root}}\images\administrators\ProgramData\TheKOS\link`" & rmdir `"{{_root}}\images\administrators\Windows\Web`""
                # a KOS key Administrators can't open: there it is a finding (under Policies, where Windows has such keys, it is passed over)
                Close-Key "{{key}}\administrators\TheKOS\Closed"
                try { [void](Get-Item -LiteralPath "HKCU:\{{key}}\administrators\TheKOS\Closed" -ErrorAction Stop); '[closed] control=opened' } catch { '[closed] control=refused' }
                Find-ImageOwners -Root '{{_root}}\images\administrators' -Software "HKCU:\{{key}}\administrators" | ForEach-Object { "[closed] $_" }
                # an Entra ID user (S-1-12-1-...) is an account too
                $entra = New-Object Security.AccessControl.DirectorySecurity
                $entra.SetSecurityDescriptorSddlForm('O:S-1-12-1-1-2-3-4G:S-1-12-1-1-2-3-4D:(A;;FA;;;S-1-12-1-1-2-3-4)(A;;FA;;;BA)')
                "[entra] $((Get-OwnerProblems $entra -Group) -join '; ')"
                # not a KOS image
                New-Item -ItemType Directory '{{_root}}\images\empty\Windows' | Out-Null
                Find-ImageOwners -Root '{{_root}}\images\empty' | ForEach-Object { "[empty] $_" }
                """);
            if (!Elevated) { Assert.Contains("failed:", o); AssertNotCi(); return; }
            foreach (var place in new[] { @"\ProgramData\TheKOS", @"\ProgramData\TheKOS\bin", @"\ProgramData\TheKOS\bin\a.txt", @"\Program Files\KOS", @"\Program Files\KOS\engine",
                         @"\Windows\co.pow", @"\Windows\Web\img0.jpg", @"registry SOFTWARE\TheKOS", @"registry SOFTWARE\TheKOS\Sub", @"registry SOFTWARE\Policies\Microsoft\Windows",
                         @"registry SOFTWARE\Microsoft", @"registry SOFTWARE\Microsoft\Made\ByTheBuild" })
            {
                Assert.Contains($"[account] {place}: owner ME", o);
                // the group only in what is KOS's alone: Microsoft's own files carry the group of the machine that made them
                var kos = place.StartsWith(@"\ProgramData\TheKOS") || place.StartsWith(@"\Program Files\KOS") || place.StartsWith(@"registry SOFTWARE\TheKOS");
                if (kos) Assert.Contains($"[account] {place}: group ME", o); else Assert.DoesNotContain($"[account] {place}: group", o);
            }
            Assert.DoesNotContain("NotInThisImage", o);
            Assert.Contains("[account] build: refused, The image names an account of a build PC in", o);
            Assert.Contains("[administrators] locked=refused", o); // the control: the key really refuses
            Assert.Contains("[administrators] count=0", o);
            Assert.Contains("[administrators] build: saved", o);
            Assert.Contains(@"[grant] \Program Files\KOS: a permission for ME", o);
            Assert.DoesNotContain("[grant] \\Program Files\\KOS: owner", o);
            Assert.Contains(@"[link] \ProgramData\TheKOS\link: a link", o);
            Assert.Contains(@"[link] \Windows\Web: a link", o);
            Assert.Equal(2, o.Split('\n').Count(l => l.StartsWith("[link] "))); // nothing read through them: their targets are the account's
            Assert.Contains("[closed] control=refused", o);
            Assert.Contains(@"[closed] registry SOFTWARE\TheKOS: a subkey was not read", o);
            Assert.Contains("[entra] owner S-1-12-1-1-2-3-4; group S-1-12-1-1-2-3-4; a permission for S-1-12-1-1-2-3-4", o);
            Assert.Contains(@"[empty] \ProgramData\TheKOS: not in the image", o);
            Assert.Contains(@"[empty] \Program Files\KOS: not in the image", o);
        }
        finally { await DeleteHostKey(key); }
    }

    [Fact]
    public void TheBuildSetsItsOwnerBeforeItCreatesAnythingAndLooksAtTheImageBeforeSavingIt()
    {
        var build = File.ReadAllText(Path.Combine(Engine.Folder, "build.ps1"));
        // right after the library loads, at the top of the script: before the mount folder, the mount and every step (T, R and the menu's keys)
        Assert.Matches(@"build-lib\.ps1'\)\r?\n(#[^\n]*\n)?Set-BuildOwner\r?\n", build);
        Assert.True(build.IndexOf("\nSet-BuildOwner", StringComparison.Ordinal) < build.IndexOf("\nfunction ", StringComparison.Ordinal));
        // in the last stage before the unmount saves the image, with the hive still loaded
        Assert.Matches(@"Invoke-Stage 'mark' \{ Edit-ImageRegistry \$MountDir 'SOFTWARE' \{[^\n]*Assert-ImageOwners \$MountDir \$root \} \}\r?\n\s*Invoke-Stage 'unmount'", build);
        // and the ISO check refuses the same things
        var check = File.ReadAllText(Path.Combine(Engine.Folder, @"..\tests\check-release-iso.ps1"));
        Assert.Matches(@"\$owners = @\(Find-ImageOwners -Root \$mount [^\n]*-Software ""HKLM:\\\$hive"" -RegistryJson [^\n]*\)\r?\n\s*foreach \(\$f in \$owners\) \{ \$found\.Add\(", check);
    }

    [Fact]
    public async Task EsdToBaseRefusesAnEsdThatIsNotTheCatalogsBeforeWritingAnything()
    {
        var esd = Path.Combine(_root, "w.esd");
        File.WriteAllText(esd, "not the file the catalog lists");
        var dest = Path.Combine(_root, "base");
        var file = Path.Combine(_root, "r.json");
        var r = await new PowerShellRunner().RunAsync(Engine.EsdToBaseScript, ["-Esd", esd, "-Sha256", new string('a', 64), "-Destination", dest, "-ResultFile", file], null, TimeSpan.FromMinutes(2), default);
        Assert.Equal(1, r.ExitCode);
        Assert.Contains("SHA-256 is not the catalog", File.ReadAllText(file)); // (the apostrophe after it is written as ')
        Assert.False(Directory.Exists(dest));
    }

    [Fact]
    public async Task OptionsAreReadWithDefaultsAndBecomeTheImagesValues()
    {
        var o = await Run("""
            $d = ConvertTo-BuildOptions ''
            "default: $(Format-BuildOptions $d) | values: $((Get-OptionValues $d | ForEach-Object { $_ -join '/' }) -join ' + ') <END"
            $b = ConvertTo-BuildOptions 'anticheat=off, profile=basic'
            "chosen: $(Format-BuildOptions $b) | values: $((Get-OptionValues $b | ForEach-Object { $_ -join '/' }) -join ' + ') <END"
            $a = ConvertTo-BuildOptions 'profile=advanced;anticheat=on;utilman=on'
            "on: $((Get-OptionValues $a | ForEach-Object { $_ -join '/' }) -join ' + ') <END"
            """);
        // A default writes only the record: the image asks for the profile and follows it for anticheat, as it always did.
        Assert.Contains("default: profile=ask;anticheat=default;utilman=off | values: BuildOptions/String/profile=ask;anticheat=default;utilman=off <END", o);
        Assert.Contains("chosen: profile=basic;anticheat=off;utilman=off | values: BuildOptions/String/profile=basic;anticheat=off;utilman=off + Profile/String/basic + AntiCheatCompat/DWord/0 <END", o);
        Assert.Contains("on: BuildOptions/String/profile=advanced;anticheat=on;utilman=on + Profile/String/advanced + AntiCheatCompat/DWord/1 + Utilman/DWord/1 <END", o);
    }

    [Theory]
    // the defaults give ONE value: the first real build failed there ("Could not convert "u" to RegistryValueKind")
    [InlineData("", "esd,winre", "BuildExtras=String:esd,winre|BuildOptions=String:profile=ask;anticheat=default;utilman=off")]
    [InlineData("profile=basic", "", "BuildExtras=String:|BuildOptions=String:profile=basic;anticheat=default;utilman=off|Profile=String:basic")]
    [InlineData("profile=basic,anticheat=on,utilman=on", "",
        "AntiCheatCompat=DWord:1|BuildExtras=String:|BuildOptions=String:profile=basic;anticheat=on;utilman=on|Profile=String:basic|Utilman=DWord:1")]
    public async Task TheMarkStageWritesTheOptionsWithTheirKinds(string options, string extras, string expected)
    {
        // the mark stage's own function, on a temporary HKCU key instead of the image's loaded SOFTWARE hive
        var key = @"Software\KosTest-" + Guid.NewGuid().ToString("N");
        try
        {
            var o = await Run($$"""
                Set-BuildMarks 'HKCU:\{{key}}\TheKOS' '{{extras}}' (ConvertTo-BuildOptions '{{options}}')
                "done"
                """);
            Assert.Contains("exit=0", o);
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\TheKOS")!;
            var got = string.Join("|", k.GetValueNames().Order(StringComparer.Ordinal).Select(n => $"{n}={k.GetValueKind(n)}:{k.GetValue(n)}"));
            Assert.Equal(expected, got);
        }
        finally { await DeleteHostKey(key); }
    }

    [Fact]
    public async Task ImageValuesAreWrittenWithTheirKindsUnderTheirHive()
    {
        // the writer the image-components step uses on the image's hives, on a temporary HKCU key
        var key = @"Software\KosTest-" + Guid.NewGuid().ToString("N");
        try
        {
            var o = await Run($$"""
                $entries = '[
                  {"hive":"SOFTWARE","key":"A\\B","name":"Dw","type":"dword","value":2962489444},
                  {"hive":"SOFTWARE","key":"A\\B","name":"Qw","type":"qword","value":5},
                  {"hive":"SOFTWARE","key":"A\\B","name":"Sz","type":"string","value":"X:\\y"},
                  {"hive":"SOFTWARE","key":"A\\B","name":"Ex","type":"expandstring","value":"%SystemRoot%\\z"},
                  {"hive":"SOFTWARE","key":"A\\B","name":"Ms","type":"multistring","value":["one","two"]},
                  {"hive":"SOFTWARE","key":"A\\B","name":"Bi","type":"binary","value":"01ff"},
                  {"hive":"SOFTWARE","key":"A\\C\\{86ca1aa0}\\InprocServer32","name":"","type":"string","value":""},
                  {"hive":"SYSTEM","key":"Other","name":"N","type":"dword","value":1}
                ]' | ConvertFrom-Json
                "software selected=$(@(Select-ImageValues $entries 'SOFTWARE').Count)"
                "wrapped selected=$(@(Select-ImageValues @(, $entries) 'SOFTWARE').Count)"   # @(... | ConvertFrom-Json) is one item
                Set-ImageValues 'HKCU:\{{key}}' (Select-ImageValues $entries 'SOFTWARE')
                "done"
                """);
            Assert.Contains("exit=0", o);
            Assert.Contains("software selected=7", o);   // the SYSTEM entry is not SOFTWARE's
            Assert.Contains("wrapped selected=7", o);
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\A\B")!;
            Assert.Equal(Microsoft.Win32.RegistryValueKind.DWord, k.GetValueKind("Dw"));
            Assert.Equal(unchecked((int)0xB0940064), k.GetValue("Dw"));
            Assert.Equal(Microsoft.Win32.RegistryValueKind.QWord, k.GetValueKind("Qw"));
            Assert.Equal(5L, k.GetValue("Qw"));
            Assert.Equal(@"X:\y", k.GetValue("Sz"));
            Assert.Equal(Microsoft.Win32.RegistryValueKind.ExpandString, k.GetValueKind("Ex"));
            Assert.Equal(@"%SystemRoot%\z", k.GetValue("Ex", null, Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames));
            Assert.Equal(new[] { "one", "two" }, (string[])k.GetValue("Ms")!);
            Assert.Equal(new byte[] { 1, 0xff }, (byte[])k.GetValue("Bi")!);
            using var d = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\A\C\{86ca1aa0}\InprocServer32")!;
            Assert.Equal(Microsoft.Win32.RegistryValueKind.String, d.GetValueKind(""));   // the default value, set and empty
            Assert.Equal("", d.GetValue(""));
        }
        finally { await DeleteHostKey(key); }
    }

    [Fact]
    public async Task UserDefaultsTakeKosExpectedsPerUserStateWithoutUserChoice()
    {
        // what every user gets at first sign-in: HKCU of kos-expected (it wins over the image's USERLOGON value of the same name), its
        // absent HKCU keys, the USERLOGON values it doesn't name; never a UserChoice (hashed per user), an HKLM value or an ifKeyExists one
        var o = await Run("""
            $expected = '{"registry":[
              {"root":"HKCU","key":"A","name":"X","type":"dword","data":"1"},
              {"root":"HKCU","key":"A","name":"Same","type":"sz","data":"fromScripts"},
              {"root":"HKCU","key":"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FileExts\\.zip\\UserChoice","name":"ProgId","type":"sz","data":"7-Zip.zip"},
              {"root":"HKLM","key":"M","name":"Y","type":"dword","data":"1"},
              {"root":"HKCU","key":"Cond","name":"Z","type":"dword","data":"1","ifKeyExists":"Cond"}],
              "keysAbsent":[{"root":"HKCU","key":"Gone"},{"root":"HKLM","key":"GoneM"}]}' | ConvertFrom-Json
            $logon = @([pscustomobject]@{ hive='USERLOGON'; key='A'; name='Same'; type='string'; value='fromImage' },
                       [pscustomobject]@{ hive='USERLOGON'; key='B'; name='W'; type='dword'; value=1 })
            Get-UserDefaults $logon $expected | ForEach-Object { "got $($_.type) $($_.key)|$($_.name)=$($_.value)" }
            """);
        Assert.Contains("exit=0", o);
        Assert.Contains("got keyabsent Gone|=", o);
        Assert.Contains("got dword A|X=1", o);
        Assert.Contains("got sz A|Same=fromScripts", o);
        Assert.Contains("got dword B|W=1", o);
        Assert.DoesNotContain("fromImage", o);
        Assert.DoesNotContain("UserChoice", o);
        Assert.DoesNotContain("GoneM", o);
        Assert.DoesNotContain("|Y=", o);
        Assert.DoesNotContain("Cond", o);
    }

    [Fact]
    public async Task TheUserRegFileHandlesBinaryDeletionsAndKeyDeletionsInHkcuOnly()
    {
        var key = @"Software\KosTest-" + Guid.NewGuid().ToString("N");
        var reg = Path.Combine(_root, "user2.reg");
        using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(key + @"\A")) k.SetValue("Old", "x");
        Microsoft.Win32.Registry.CurrentUser.CreateSubKey(key + @"\Gone\Child").Dispose();
        try
        {
            var o = await Run($$"""
                $e = @([pscustomobject]@{ key = '{{key}}\Gone'; name = ''; type = 'keyabsent'; value = $null },
                       [pscustomobject]@{ key = '{{key}}\A'; name = 'Bin'; type = 'binary'; value = '9012038010000000' },
                       [pscustomobject]@{ key = '{{key}}\A'; name = 'Old'; type = 'absent'; value = $null },
                       [pscustomobject]@{ key = '{{key}}\A'; name = 'S'; type = 'sz'; value = 'v' })
                $text = ConvertTo-UserRegFile $e
                "sections=$(([regex]::Matches($text, '(?m)^\[')).Count) hkcu=$(([regex]::Matches($text, '(?m)^\[-?HKEY_CURRENT_USER\\')).Count)"
                [IO.File]::WriteAllText('{{reg}}', $text, [Text.Encoding]::Unicode)
                "import=$(Invoke-Native reg.exe @('import', '{{reg}}') -Quiet)"
                try { ConvertTo-UserRegFile @([pscustomobject]@{ key = 'K'; name = 'B'; type = 'binary'; value = 'zz' }) | Out-Null; 'nothex=accepted' } catch { 'nothex=refused' }
                """);
            Assert.Contains("sections=2 hkcu=2", o);   // every section is HKEY_CURRENT_USER
            Assert.Contains("import=0", o);
            Assert.Contains("nothex=refused", o);
            Assert.Null(Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\Gone"));
            using var a = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\A")!;
            Assert.Equal(new byte[] { 0x90, 0x12, 0x03, 0x80, 0x10, 0, 0, 0 }, (byte[])a.GetValue("Bin")!);
            Assert.Null(a.GetValue("Old"));
            Assert.Equal("v", a.GetValue("S"));
        }
        finally { await DeleteHostKey(key); }
    }

    [Fact]
    public async Task TheRealUserDefaultsAreAnHkcuOnlyFileWithoutUserChoice()
    {
        // the file the build writes, from the real kos-expected.json and registry.json
        var o = await Run($$"""
            $values = Get-Content -Raw (Join-Path $ImageData 'registry.json') | ConvertFrom-Json
            $expected = Get-Content -Raw '{{Path.GetFullPath(Path.Combine(Engine.Folder, "..", @"src\ProgramData\TheKOS\bin\2\kos-expected.json"))}}' | ConvertFrom-Json
            $text = ConvertTo-UserRegFile (Get-UserDefaults (Select-ImageValues $values 'USERLOGON') $expected)
            $sections = ([regex]::Matches($text, '(?m)^\[')).Count
            "sections=$sections hkcu=$(([regex]::Matches($text, '(?m)^\[-?HKEY_CURRENT_USER\\')).Count) userchoice=$(([regex]::Matches($text, 'UserChoice')).Count)"
            "classic=$($text.Contains('{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32]'))"
            """);
        var m = System.Text.RegularExpressions.Regex.Match(o, @"sections=(\d+) hkcu=(\d+) userchoice=(\d+)");
        Assert.True(m.Success, o);
        Assert.True(int.Parse(m.Groups[1].Value) > 100, o);
        Assert.Equal(m.Groups[1].Value, m.Groups[2].Value);
        Assert.Equal("0", m.Groups[3].Value);
        Assert.Contains("classic=True", o);   // the image's USERLOGON values are in it too
    }

    [Fact]
    public async Task EveryOpenCommandLaterUsersGetIsAWholeCommandLine()
    {
        // kos-expected once cut 7zip-pexp.bat's /d "\"C:\Program Files\...\7zFM.exe\" \"%%1\"" at the first escaped quote: every later
        // user's archives then opened with "\"C:\Program". Every shell command they get names an .exe and passes the file on, except the two
        // Game Bar links, which are to open nothing: exactly systray.exe.
        var o = await Run($$"""
            $values = Get-Content -Raw (Join-Path $ImageData 'registry.json') | ConvertFrom-Json
            $expected = Get-Content -Raw '{{Path.GetFullPath(Path.Combine(Engine.Folder, "..", @"src\ProgramData\TheKOS\bin\2\kos-expected.json"))}}' | ConvertFrom-Json
            $all = Get-UserDefaults (Select-ImageValues $values 'USERLOGON') $expected
            $cmds = @($all | Where-Object { $_.key -match '\\shell\\[^\\]+\\command$' -and $_.type -in 'sz', 'string' })
            "commands=$($cmds.Count)"
            $links = @($cmds | Where-Object { $_.key -in 'Software\Classes\ms-gamebar\shell\open\command', 'Software\Classes\ms-gamingoverlay\shell\open\command' -and $_.value -ceq '"C:\Windows\System32\systray.exe"' })
            "links=$($links.Count)"
            $cmds | Where-Object { $_ -notin $links -and $_.value -notmatch '^"[A-Z]:\\[^"]+\.exe" "%1"$' } | ForEach-Object { "BAD $($_.key) = $($_.value)" }
            """);
        Assert.Matches(@"commands=(3[8-9]|[4-9]\d)", o);   // the 38 7-Zip archive types at least
        Assert.Contains("links=2", o);
        Assert.DoesNotContain("BAD ", o);
    }

    [Fact]
    public async Task ProfileValuesGoIntoTheDefaultProfileWithTheirKindsAndDeletions()
    {
        var key = @"Software\KosTest-" + Guid.NewGuid().ToString("N");
        using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(key + @"\Policies\A")) k.SetValue("Old", 1);
        Microsoft.Win32.Registry.CurrentUser.CreateSubKey(key + @"\Gone\Child").Dispose();
        try
        {
            var o = await Run($$"""
                Set-DefaultProfileValues 'HKCU:\{{key}}' @(
                    [pscustomobject]@{ key = 'Gone'; name = ''; type = 'keyabsent'; value = $null },
                    [pscustomobject]@{ key = 'Policies\A'; name = 'Old'; type = 'absent'; value = $null },
                    [pscustomobject]@{ key = 'Policies\A'; name = 'D'; type = 'dword'; value = '1' },
                    [pscustomobject]@{ key = 'Policies\A'; name = 'S'; type = 'sz'; value = 'x y' },
                    [pscustomobject]@{ key = 'Policies\B'; name = 'Bin'; type = 'binary'; value = '0a0b' })
                try { Set-DefaultProfileValues 'HKLM:\SOFTWARE' @() ; 'host=accepted' } catch { 'host=refused' }
                """);
            Assert.Contains("host=refused", o);
            Assert.Null(Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\Gone"));
            using var a = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\Policies\A")!;
            Assert.Null(a.GetValue("Old"));
            Assert.Equal(1, a.GetValue("D"));
            Assert.Equal("x y", a.GetValue("S"));
            using var b = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\Policies\B")!;
            Assert.Equal(new byte[] { 0x0a, 0x0b }, (byte[])b.GetValue("Bin")!);
        }
        finally { await DeleteHostKey(key); }
    }

    [Fact]
    public void LaterUsersRegFileHoldsOnlyClassesAndTheRestGoesToTheDefaultProfile()
    {
        var step = File.ReadAllText(Path.Combine(Engine.Folder, @"steps\install\02-image-components.ps1"));
        Assert.Contains("ConvertTo-UserRegFile $classes", step);
        Assert.Contains("Set-DefaultProfileValues $root $profileValues", step);
        Assert.Contains(@"$classes = @($logon | Where-Object { $_.key -match '^Software\\Classes\\' })", step);
    }

    [Theory]
    [InlineData("path")]      // a link on the way to a value: refused before anything is written
    [InlineData("inside")]    // a link inside a key that is deleted: the link goes, never what it points to
    public async Task ProfileValuesNeverFollowARegistryLink(string where)
    {
        var key = @"Software\KosTest-" + Guid.NewGuid().ToString("N");
        try
        {
            var o = await Run($$"""
                Add-Type -TypeDefinition @'
                using System; using System.Runtime.InteropServices;
                public static class KosLinkTest3 {
                    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegCreateKeyEx(UIntPtr h, string sub, int r, string c, int o, int sam, IntPtr s, out UIntPtr res, out int d);
                    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegSetValueEx(UIntPtr h, string n, int r, int t, byte[] d, int s);
                    [DllImport("advapi32.dll")] static extern int RegCloseKey(UIntPtr h);
                    public static int Make(string link, string target) {
                        UIntPtr h; int d;
                        int rc = RegCreateKeyEx(new UIntPtr(0x80000001u), link, 0, null, 2, 0xF003F | 0x20, IntPtr.Zero, out h, out d);
                        if (rc != 0) return rc;
                        var b = System.Text.Encoding.Unicode.GetBytes(target);
                        rc = RegSetValueEx(h, "SymbolicLinkValue", 0, 6, b, b.Length); RegCloseKey(h); return rc;
                    }
                }
                '@
                $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
                New-Item 'HKCU:\{{key}}\Target\Sub' -Force | Out-Null
                New-ItemProperty 'HKCU:\{{key}}\Target' -Name Keep -Value 1 -PropertyType DWord | Out-Null
                New-Item 'HKCU:\{{key}}\Profile\Gone' -Force | Out-Null
                $link = if ('{{where}}' -eq 'path') { '{{key}}\Profile\Policies' } else { '{{key}}\Profile\Gone\Inner' }
                "link=$([KosLinkTest3]::Make($link, "\REGISTRY\USER\$sid\{{key}}\Target"))"
                $entries = if ('{{where}}' -eq 'path') {
                    @([pscustomobject]@{ key = 'Policies\Sub'; name = 'Keep'; type = 'absent'; value = $null },
                      [pscustomobject]@{ key = 'Policies'; name = 'New'; type = 'dword'; value = '7' })
                } else { @([pscustomobject]@{ key = 'Gone'; name = ''; type = 'keyabsent'; value = $null }) }
                try { Set-DefaultProfileValues 'HKCU:\{{key}}\Profile' $entries; 'set=done' } catch { "set=refused $_" }
                $t = Get-Item 'HKCU:\{{key}}\Target'
                "keep=$($t.GetValue('Keep')) new=$($t.GetValue('New')) sub=$(Test-Path 'HKCU:\{{key}}\Target\Sub') gone=$(Test-Path 'HKCU:\{{key}}\Profile\Gone')"
                """);
            Assert.Contains("link=0", o);
            Assert.Contains("keep=1 new= sub=True", o);   // the target is untouched either way
            if (where == "path") Assert.Contains("is a registry link: refused", o);
            else { Assert.Contains("set=done", o); Assert.Contains("gone=False", o); }
        }
        finally { await DeleteHostKey(key); }
    }

    [Fact]
    public async Task FirstSignInValuesBecomeARegFileThatImportsIntoTheUser()
    {
        // the values NTLite set at each user's first sign-in (HKCU\Software\Classes can't be seeded through the default user's NTUSER.DAT)
        var key = @"Software\KosTest-" + Guid.NewGuid().ToString("N");
        var reg = Path.Combine(_root, "user.reg");
        try
        {
            var o = await Run($$"""
                $e = @([pscustomobject]@{ hive = 'USERLOGON'; key = '{{key}}\Classes\CLSID\{86ca1aa0}\InprocServer32'; name = ''; type = 'string'; value = '' },
                       [pscustomobject]@{ hive = 'USERLOGON'; key = '{{key}}\A'; name = 'BagMRU Size'; type = 'dword'; value = 1 },
                       [pscustomobject]@{ hive = 'USERLOGON'; key = '{{key}}\A'; name = 'S'; type = 'string'; value = 'C:\x "y"' })
                [IO.File]::WriteAllText('{{reg}}', (ConvertTo-UserRegFile $e), [Text.Encoding]::Unicode)
                $rc = Invoke-Native reg.exe @('import', '{{reg}}') -Quiet
                "import=$rc"
                try { ConvertTo-UserRegFile @([pscustomobject]@{ hive = 'USERLOGON'; key = 'K'; name = 'Q'; type = 'qword'; value = 1 }) | Out-Null; 'qword=accepted' } catch { 'qword=refused' }
                # a line break would start a section of its own (an HKEY_LOCAL_MACHINE one, imported by an administrator)
                try { ConvertTo-UserRegFile @([pscustomobject]@{ hive = 'USERLOGON'; key = 'K'; name = 'N'; type = 'string'; value = "x`r`n[HKEY_LOCAL_MACHINE\SOFTWARE\Evil]" }) | Out-Null; 'newline=accepted' } catch { 'newline=refused' }
                """);
            Assert.Contains("import=0", o);
            Assert.Contains("qword=refused", o);
            Assert.Contains("newline=refused", o);
            using var d = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\Classes\CLSID\{86ca1aa0}\InprocServer32")!;
            Assert.Equal("", d.GetValue(""));
            using var a = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\A")!;
            Assert.Equal(1, a.GetValue("BagMRU Size"));
            Assert.Equal("C:\\x \"y\"", a.GetValue("S"));
        }
        finally { await DeleteHostKey(key); }
    }

    [Fact]
    public async Task ImageValuesGetPastAKeyWhoseAclRefusesAdministrators()
    {
        // offline hives have TrustedInstaller keys that refuse Administrators (the first real run failed there): a key whose ACL only lets
        // SYSTEM read, where a plain write is refused and the build's writer still writes, under it too
        var key = @"Software\KosTest-" + Guid.NewGuid().ToString("N");
        try
        {
            var o = await Run($$"""
                $k = 'HKCU:\{{key}}\Locked'
                New-Item $k -Force | Out-Null
                $open = New-Object Security.AccessControl.RegistrySecurity
                $open.AddAccessRule((New-Object Security.AccessControl.RegistryAccessRule([Security.Principal.WindowsIdentity]::GetCurrent().User, 'FullControl', 'ContainerInherit', 'None', 'Allow')))
                $acl = Get-Acl $k
                $acl.SetAccessRuleProtection($true, $false)
                foreach ($r in @($acl.Access)) { [void]$acl.RemoveAccessRule($r) }
                $acl.AddAccessRule((New-Object Security.AccessControl.RegistryAccessRule((New-Object Security.Principal.SecurityIdentifier 'S-1-5-18'), 'ReadKey', 'Allow')))
                Set-Acl $k $acl
                try { New-ItemProperty $k -Name Plain -Value 1 -ErrorAction Stop | Out-Null; 'plain=written' } catch { 'plain=refused' }
                Set-ImageValues 'HKCU:\{{key}}' @([pscustomobject]@{ hive = 'SOFTWARE'; key = 'Locked'; name = 'V'; type = 'dword'; value = 7 },
                                                  [pscustomobject]@{ hive = 'SOFTWARE'; key = 'Locked\Sub'; name = 'W'; type = 'string'; value = 'x' })
                # the privileges are off again afterwards (a child process inherits the token's state)
                $priv = & (Join-Path $env:SystemRoot 'System32\whoami.exe') /priv | Select-String 'SeRestorePrivilege'
                "restore-after=$(if ("$priv" -match 'Disabled') { 'off' } else { 'on' })"
                # the owner can always change the ACL back (Set-Acl would first need to read the key)
                $rk = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('{{key}}\Locked', 'ReadWriteSubTree', 'ChangePermissions')
                $rk.SetAccessControl($open); $rk.Close()
                $rk = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('{{key}}' + '\Locked\Sub', 'ReadWriteSubTree', 'ChangePermissions')
                $rk.SetAccessControl($open); $rk.Close()
                "done"
                """);
            Assert.Contains("plain=refused", o);   // control: the ACL really refuses
            Assert.Contains("restore-after=off", o);
            Assert.Contains("exit=0", o);
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\Locked")!;
            Assert.Equal(7, k.GetValue("V"));
            using var s = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\Locked\Sub")!;
            Assert.Equal("x", s.GetValue("W"));
        }
        finally { await DeleteHostKey(key); }
    }

    [Fact]
    public async Task AnOwnersKeyIsDeletedPastAnAclThatRefusesAdministrators()
    {
        // a package's Owners key belongs to TrustedInstaller: a key only SYSTEM may read is deleted by the backup-mode delete; a key with
        // subkeys is refused (only a leaf is deleted), a missing one is reported as missing and not left behind
        var key = @"Software\KosTest-" + Guid.NewGuid().ToString("N");
        try
        {
            var o = await Run($$"""
                $k = 'HKCU:\{{key}}\Pkg\Owners'
                New-Item $k -Force | Out-Null
                New-ItemProperty $k -Name 'Parent~31bf3856ad364e35~amd64~~10.0.1' -Value 1 -PropertyType DWord | Out-Null
                New-Item 'HKCU:\{{key}}\Tree\Child' -Force | Out-Null
                $acl = Get-Acl $k
                $acl.SetAccessRuleProtection($true, $false)
                foreach ($r in @($acl.Access)) { [void]$acl.RemoveAccessRule($r) }
                $acl.AddAccessRule((New-Object Security.AccessControl.RegistryAccessRule((New-Object Security.Principal.SecurityIdentifier 'S-1-5-18'), 'ReadKey', 'Allow')))
                Set-Acl $k $acl
                try { Remove-Item $k -ErrorAction Stop; 'plain=deleted' } catch { 'plain=refused' }
                Initialize-KosRegWriter
                [KosRegWriter]::Privileges($true)
                try {
                    "owners=$([KosRegWriter]::DeleteLeaf($false, '{{key}}\Pkg\Owners'))"
                    "missing=$([KosRegWriter]::DeleteLeaf($false, '{{key}}\Pkg\Nothing'))"
                    try { [void][KosRegWriter]::DeleteLeaf($false, '{{key}}\Tree'); 'tree=deleted' } catch { 'tree=refused' }
                } finally { [KosRegWriter]::Privileges($false) }
                """);
            Assert.Contains("plain=refused", o);   // control: the ACL really refuses
            Assert.Contains("owners=True", o);
            Assert.Contains("missing=False", o);
            Assert.Contains("tree=refused", o);
            using var pkg = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\Pkg")!;
            Assert.Empty(pkg.GetSubKeyNames());   // Owners gone, Nothing not left behind
            Assert.NotNull(Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\Tree\Child"));
        }
        finally { await DeleteHostKey(key); }
    }

    [Fact]
    public async Task AnOwnersKeyThatIsARegistryLinkIsDeletedItselfNotItsTarget()
    {
        // a crafted hive could make Owners a link to another key: the delete must take the link, never what it points to
        var key = @"Software\KosTest-" + Guid.NewGuid().ToString("N");
        try
        {
            var o = await Run($$"""
                Add-Type -TypeDefinition @'
                using System; using System.Runtime.InteropServices;
                public static class KosLinkTest {
                    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegCreateKeyEx(UIntPtr h, string sub, int r, string c, int o, int sam, IntPtr s, out UIntPtr res, out int d);
                    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegSetValueEx(UIntPtr h, string n, int r, int t, byte[] d, int s);
                    [DllImport("advapi32.dll")] static extern int RegCloseKey(UIntPtr h);
                    public static int Make(string link, string target) {
                        UIntPtr h; int d;
                        int rc = RegCreateKeyEx(new UIntPtr(0x80000001u), link, 0, null, 2, 0xF003F | 0x20, IntPtr.Zero, out h, out d);
                        if (rc != 0) return rc;
                        var b = System.Text.Encoding.Unicode.GetBytes(target);
                        rc = RegSetValueEx(h, "SymbolicLinkValue", 0, 6, b, b.Length); RegCloseKey(h); return rc;
                    }
                }
                '@
                New-Item 'HKCU:\{{key}}\Target' -Force | Out-Null
                New-ItemProperty 'HKCU:\{{key}}\Target' -Name Keep -Value 1 -PropertyType DWord | Out-Null
                New-Item 'HKCU:\{{key}}\Pkg' -Force | Out-Null
                $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
                "link=$([KosLinkTest]::Make('{{key}}\Pkg\Owners', "\REGISTRY\USER\$sid\{{key}}\Target"))"
                "through=$((Get-ItemProperty 'HKCU:\{{key}}\Pkg\Owners' -ErrorAction SilentlyContinue).Keep)"
                Initialize-KosRegWriter
                [KosRegWriter]::Privileges($true)
                try { "deleted=$([KosRegWriter]::DeleteLeaf($false, '{{key}}\Pkg\Owners'))" } finally { [KosRegWriter]::Privileges($false) }
                """);
            Assert.Contains("link=0", o);
            Assert.Contains("through=1", o);   // control: the link really leads to Target
            Assert.Contains("deleted=True", o);
            using var target = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\Target");
            Assert.NotNull(target);
            Assert.Equal(1, target!.GetValue("Keep"));
            using var pkg = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\Pkg")!;
            Assert.Empty(pkg.GetSubKeyNames());
        }
        finally { await DeleteHostKey(key); }   // a link left behind by a failed run is removed as a link
    }

    [Theory]
    [InlineData(@"Microsoft")]                    // a key on the way to Packages
    [InlineData(@"Microsoft\Windows\CurrentVersion\Component Based Servicing\Packages\A-Package~31bf3856ad364e35~amd64~~10.0.1")]   // a package key
    public async Task UnlockingRefusesALinkAnywhereOnThePathAndLeavesItsTargetAlone(string linked)
    {
        var key = @"Software\KosTest-" + Guid.NewGuid().ToString("N");
        try
        {
            var o = await Run($$"""
                Add-Type -TypeDefinition @'
                using System; using System.Runtime.InteropServices;
                public static class KosLinkTest2 {
                    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegCreateKeyEx(UIntPtr h, string sub, int r, string c, int o, int sam, IntPtr s, out UIntPtr res, out int d);
                    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegSetValueEx(UIntPtr h, string n, int r, int t, byte[] d, int s);
                    [DllImport("advapi32.dll")] static extern int RegCloseKey(UIntPtr h);
                    public static int Make(string link, string target) {
                        UIntPtr h; int d;
                        int rc = RegCreateKeyEx(new UIntPtr(0x80000001u), link, 0, null, 2, 0xF003F | 0x20, IntPtr.Zero, out h, out d);
                        if (rc != 0) return rc;
                        var b = System.Text.Encoding.Unicode.GetBytes(target);
                        rc = RegSetValueEx(h, "SymbolicLinkValue", 0, 6, b, b.Length); RegCloseKey(h); return rc;
                    }
                }
                '@
                $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
                # the target looks like a servicing tree with the family's package in it (as the host's would)
                $tp = if ('{{linked}}' -eq 'Microsoft') { 'HKCU:\{{key}}\Target\Windows\CurrentVersion\Component Based Servicing\Packages\A-Package~31bf3856ad364e35~amd64~~10.0.1' } else { 'HKCU:\{{key}}\Target' }
                New-Item "$tp\Owners" -Force | Out-Null
                New-ItemProperty $tp -Name Visibility -Value 2 -PropertyType DWord | Out-Null
                $parent = Split-Path '{{key}}\Image\{{linked}}'
                New-Item "HKCU:\$parent" -Force | Out-Null
                "link=$([KosLinkTest2]::Make('{{key}}\Image\{{linked}}', "\REGISTRY\USER\$sid\{{key}}\Target"))"
                try { Unlock-ImagePackages 'HKCU:\{{key}}\Image' @('A-Package') | Out-Null; 'unlock=done' } catch { "unlock=refused $_" }
                "visibility=$((Get-ItemProperty $tp).Visibility) owners=$(Test-Path "$tp\Owners")"
                Initialize-KosRegWriter; [KosRegWriter]::Privileges($true)
                try { [void][KosRegWriter]::DeleteLeaf($false, '{{key}}\Image\{{linked}}') } finally { [KosRegWriter]::Privileges($false) }
                """);
            Assert.Contains("link=0", o);
            Assert.Contains("unlock=refused", o);
            Assert.Contains("is a registry link", o);
            Assert.Contains("visibility=2 owners=True", o);   // what the link points to is untouched
        }
        finally { await DeleteHostKey(key); }
    }

    [Fact]
    public async Task UnlockingMakesOnlyTheFamiliesPackagesRemovableAndNeverTouchesTheHostsServicing()
    {
        var key = @"Software\KosTest-" + Guid.NewGuid().ToString("N");
        var pk = key + @"\Microsoft\Windows\CurrentVersion\Component Based Servicing\Packages";
        try
        {
            var o = await Run($$"""
                foreach ($n in 'A-Package~31bf3856ad364e35~amd64~~10.0.1', 'A-Package~31bf3856ad364e35~amd64~en-US~10.0.1', 'B-Package~31bf3856ad364e35~amd64~~10.0.1') {
                    New-Item "HKCU:\{{pk}}\$n\Owners" -Force | Out-Null
                    New-ItemProperty "HKCU:\{{pk}}\$n" -Name Visibility -Value 2 -PropertyType DWord | Out-Null
                    New-ItemProperty "HKCU:\{{pk}}\$n\Owners" -Name 'Parent~31bf3856ad364e35~amd64~~10.0.1' -Value 0x20070 -PropertyType DWord | Out-Null
                }
                "names=$((Unlock-ImagePackages 'HKCU:\{{key}}' @('A-Package')) -join ',')"
                try { Unlock-ImagePackages 'HKLM:\SOFTWARE' @('A-Package') | Out-Null; 'host=accepted' } catch { 'host=refused' }
                try { Unlock-ImagePackages 'HKLM:\KOS_SOFTWARE\x' @('A-Package') | Out-Null; 'sub=accepted' } catch { 'sub=refused' }
                """);
            Assert.Contains("names=A-Package~31bf3856ad364e35~amd64~~10.0.1,A-Package~31bf3856ad364e35~amd64~en-US~10.0.1", o);
            Assert.Contains("unlocked: A-Package~31bf3856ad364e35~amd64~~10.0.1 (owners: Parent~31bf3856ad364e35~amd64~~10.0.1)", o);   // the log names the parent
            Assert.Contains("host=refused", o);
            Assert.Contains("sub=refused", o);
            foreach (var n in new[] { "A-Package~31bf3856ad364e35~amd64~~10.0.1", "A-Package~31bf3856ad364e35~amd64~en-US~10.0.1" })
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(pk + "\\" + n)!;
                Assert.Equal(1, k.GetValue("Visibility"));
                Assert.Empty(k.GetSubKeyNames());
            }
            using var b = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(pk + @"\B-Package~31bf3856ad364e35~amd64~~10.0.1")!;
            Assert.Equal(2, b.GetValue("Visibility"));   // another family is left as it was
            Assert.Equal(new[] { "Owners" }, b.GetSubKeyNames());
        }
        finally { await DeleteHostKey(key); }
    }

    [Fact]
    public void PackagesAreUnlockedOnlyAfterTheImagesHivesAreCheckedForLinks()
    {
        var step = File.ReadAllText(Path.Combine(Engine.Folder, @"steps\install\02-image-components.ps1"));
        var check = step.IndexOf("Assert-NoLinkInPath (Join-Path $Mount $p)", StringComparison.Ordinal);
        var unlock = step.IndexOf("Unlock-ImagePackages $root", StringComparison.Ordinal);
        Assert.True(check > 0 && unlock > 0, "markers not found");
        Assert.True(check < unlock, "Unlock-ImagePackages runs before the link check of the image's SOFTWARE hive");
    }

    [Fact]
    public async Task PackageFamiliesMatchWholeNamesInEveryVersionArchAndLanguage()
    {
        var o = await Run("""
            $names = 'A-Package~31bf3856ad364e35~amd64~~10.0.26100.1591', 'A-Package~31bf3856ad364e35~amd64~~10.0.26100.9818',
                     'A-Package~31bf3856ad364e35~amd64~en-US~10.0.26100.1', 'A-Package~31bf3856ad364e35~wow64~~10.0.26100.1',
                     'A-Package-Wrapper~31bf3856ad364e35~amd64~~10.0.1', 'A-WOW64-Package~31bf3856ad364e35~amd64~~10.0.1',
                     'X-A-Package~31bf3856ad364e35~amd64~~10.0.1', 'A-Package~0000000000000000~amd64~~10.0.1', 'B.C-Package~31bf3856ad364e35~amd64~~1.0'
            "got=$((Select-PackageKeys $names @('A-Package', 'B.C-Package')) -join ',')"
            "dot=$(@(Select-PackageKeys @('BxC-Package~31bf3856ad364e35~amd64~~1.0') @('B.C-Package')).Count)"
            try { Select-PackageKeys $names @('A.*') | Out-Null; 'pattern=accepted' } catch { 'pattern=refused' }
            """);
        Assert.Contains("got=A-Package~31bf3856ad364e35~amd64~~10.0.26100.1591,A-Package~31bf3856ad364e35~amd64~~10.0.26100.9818,"
            + "A-Package~31bf3856ad364e35~amd64~en-US~10.0.26100.1,A-Package~31bf3856ad364e35~wow64~~10.0.26100.1,B.C-Package~31bf3856ad364e35~amd64~~1.0", o);
        Assert.Contains("dot=0", o);   // '.' is literal
        Assert.Contains("pattern=refused", o);
    }

    [Theory]
    [InlineData("profile=extreme", "is not one of")]   // a value the image doesn't know
    [InlineData("profile=Basic", "is not one of")]     // exact lower case
    [InlineData("smartscreen=on", "Unknown option")]
    [InlineData("defender=removed", "Unknown option")]   // Defender is always removed: no option
    [InlineData("utilman=yes", "is not one of")]
    [InlineData("profile", "expected key=value")]
    [InlineData("profile=basic;x", "expected key=value")]
    [InlineData("profile=basic' -Run 'r", "expected key=value")]
    public async Task AnOptionOutsideTheListIsRefused(string text, string reason)
    {
        var o = await Run($$"""
            try { $null = ConvertTo-BuildOptions '{{text.Replace("'", "''")}}'; 'ACCEPTED' } catch { "refused: $($_.Exception.Message)" }
            """);
        Assert.DoesNotContain("ACCEPTED", o);
        Assert.Contains(reason, o);
    }

    [Fact]
    public async Task AResumeWithOtherOptionsIsRefusedAndTheSameOnesResume()
    {
        FakeBase();
        Environment.SetEnvironmentVariable("FAKE_MOUNT", "M1");
        await Run("""
            $script:State = New-BuildState 't' $IsoDir $MountDir $OutIso @() 'profile=basic;anticheat=default;utilman=off'
            Invoke-Stage 'a' { }
            """);
        var o = await Run("""
            try { $null = Resolve-Resume $script:StateFile 't' $IsoDir $MountDir $OutIso @() $false 'profile=advanced;anticheat=default;utilman=off' $true; 'RESUMED-OTHER' } catch { "refused: $($_.Exception.Message)" }
            try { $s = Resolve-Resume $script:StateFile 't' $IsoDir $MountDir $OutIso @() $false 'profile=basic;anticheat=default;utilman=off' $true; "same: $($s.options)" } catch { "same refused: $($_.Exception.Message)" }
            try { $s = Resolve-Resume $script:StateFile 't' $IsoDir $MountDir $OutIso @() $false '' $false; "none given: $($s.options)" } catch { "none refused: $($_.Exception.Message)" }
            """);
        Assert.DoesNotContain("RESUMED-OTHER", o);
        Assert.Contains("other options", o);
        Assert.Contains("same: profile=basic;anticheat=default;utilman=off", o);
        Assert.Contains("none given: profile=basic;anticheat=default;utilman=off", o); // the stopped build's own
    }

    [Fact]
    public async Task StagesAreMarkedRecordedAndAFailureStopsTheRecord()
    {
        FakeBase();
        Environment.SetEnvironmentVariable("FAKE_MOUNT", null);
        var o = await Run("""
            $script:State = New-BuildState 't' $IsoDir $MountDir $OutIso @('lockapp')
            Invoke-Stage 'a' { 'running a' }
            try { Invoke-Stage 'b' { throw 'b broke' } } catch { "caught: $($_.Exception.Message)" }
            """);
        Assert.Contains("##kos stage a start", o);
        Assert.Contains("##kos stage a done", o);
        Assert.Contains("##kos stage b start", o);
        Assert.Contains("##kos stage b fail", o);
        Assert.DoesNotContain("##kos stage b done", o);
        Assert.Contains("caught: b broke", o);
        var state = File.ReadAllText(StateFile);
        Assert.Contains("\"a\"", state);
        Assert.DoesNotContain("\"b\"", state);
        Assert.Contains("lockapp", state);
    }

    async Task<string> StopAfterA(string mount = "M1")
    {
        FakeBase();
        Environment.SetEnvironmentVariable("FAKE_MOUNT", mount);
        return await Run("""
            $script:State = New-BuildState 't' $IsoDir $MountDir $OutIso @('lockapp')
            Invoke-Stage 'a' { }
            """);
    }

    [Fact]
    public async Task AResumedBuildSkipsTheFinishedStagesAndRunsTheRest()
    {
        await StopAfterA();
        var o = await Run("""
            $script:State = Resolve-Resume $script:StateFile 't' $IsoDir $MountDir $OutIso @() $false
            "extras: $($State.extras -join ',')"
            Invoke-Stage 'a' { 'ran a again' }
            Invoke-Stage 'b' { 'ran b' }
            """);
        Assert.Contains("##kos stage a skip", o);
        Assert.DoesNotContain("ran a again", o);
        Assert.Contains("ran b", o);
        Assert.Contains("##kos stage b done", o);
        Assert.Contains("extras: lockapp", o); // the stopped build's extras, not new ones
    }

    [Theory]
    [InlineData("$OutIso = $OutIso + '.other'", "outIso")]                                          // another output
    [InlineData("$k = 'r'", "kind")]                                                                  // T stopped, R resumed
    [InlineData("$given = @('winre'); $isGiven = $true", "other extras")]
    [InlineData("Set-Content (Join-Path $IsoDir 'sources\\install.wim') 'changed'", "changed since")] // a file changed by hand
    [InlineData("$env:FAKE_MOUNT = 'M2'", "changed since")]                                           // mounted again: steps never ran on it
    [InlineData("Remove-Item $script:StateFile", "no stopped build")]
    public async Task ResumeIsRefusedWhenTheBuildIsNotTheSame(string change, string reason)
    {
        await StopAfterA();
        var o = await Run($$"""
            $k = 't'; $given = @(); $isGiven = $false
            {{change}}
            try { $null = Resolve-Resume $script:StateFile $k $IsoDir $MountDir $OutIso $given $isGiven; 'RESUMED' } catch { "refused: $($_.Exception.Message)" }
            """);
        Assert.DoesNotContain("RESUMED", o);
        Assert.Contains(reason, o);
    }

    [Fact]
    public async Task TheSameExtrasGivenAgainInAnotherOrderStillResume()
    {
        FakeBase();
        Environment.SetEnvironmentVariable("FAKE_MOUNT", "M1");
        await Run("""
            $script:State = New-BuildState 't' $IsoDir $MountDir $OutIso @('winre', 'lockapp')
            Invoke-Stage 'a' { }
            """);
        var o = await Run("""
            try { $null = Resolve-Resume $script:StateFile 't' $IsoDir $MountDir $OutIso @('lockapp', 'winre') $true; 'RESUMED' } catch { "refused: $($_.Exception.Message)" }
            """);
        Assert.Contains("RESUMED", o);
    }
}
