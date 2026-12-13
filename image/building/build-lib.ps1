# Functions build.ps1 loads (dot-sourced) and the tests load on their own: native commands that can't end the build through their
# stderr, the stage markers KOS Builder reads, and the state file a stopped build is resumed from.

# Runs a native command and shows its output (stderr included) as text; returns its exit code. Windows PowerShell 5.1 turns each stderr
# line into an error when the build's output is redirected inside PowerShell (*>, 2>&1), and with ErrorActionPreference Stop the first
# one ended the build: oscdimg writes its progress to stderr. Here stderr is only text, and the caller decides on the exit code.
function Invoke-Native([string]$Exe, [string[]]$Arguments, [switch]$Quiet) {
    $ErrorActionPreference = 'Continue'
    & $Exe @Arguments 2>&1 | ForEach-Object { if (-not $Quiet) { Write-Host "$_" } }
    return $LASTEXITCODE
}

# Throws when the path or any folder above it is a link (junction, symbolic link, mount point): an elevated write would follow it.
function Assert-NoLinkInPath([string]$Path) {
    $p = [IO.Path]::GetFullPath($Path)
    while ($p) {
        if ((Test-Path -LiteralPath $p) -and ((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "$p is a link: refused." }
        $parent = [IO.Path]::GetDirectoryName($p)
        if ($parent -eq $p) { break }
        $p = $parent
    }
}

# A NEW folder only administrators can write (owner Administrators, no inherited rights; SYSTEM and Administrators full, Users read),
# born with that ACL in one call: there is no moment a standard user's program could open it, or plant a link in it, before DISM or a
# copy writes. A folder that already exists is refused (someone may already hold a handle to it).
function New-ProtectedFolder([string]$Path) {
    Assert-NoLinkInPath $Path
    if (Test-Path -LiteralPath $Path) { throw "$Path already exists: choose a new folder." }
    $parent = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Path))
    if ($parent -and -not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Force -Path $parent | Out-Null; Assert-NoLinkInPath $parent }
    $sec = New-Object Security.AccessControl.DirectorySecurity
    $admins = New-Object Security.Principal.SecurityIdentifier 'S-1-5-32-544'
    $sec.SetOwner($admins)
    $sec.SetAccessRuleProtection($true, $false)
    $inherit = [Security.AccessControl.InheritanceFlags]'ContainerInherit, ObjectInherit'
    foreach ($r in @(@('S-1-5-18', 'FullControl'), @('S-1-5-32-544', 'FullControl'), @('S-1-5-32-545', 'ReadAndExecute'))) {
        $sec.AddAccessRule((New-Object Security.AccessControl.FileSystemAccessRule((New-Object Security.Principal.SecurityIdentifier $r[0]), $r[1], $inherit, 'None', 'Allow')))
    }
    [IO.Directory]::CreateDirectory($Path, $sec) | Out-Null
    Assert-NoLinkInPath $Path
}

# Makes Administrators the default owner and primary group of what this process and the ones it starts (robocopy, DISM, reg, the .cmd
# steps) create from now on: the files, folders and registry keys the build puts in the image. Windows takes a new object's owner and
# group, and what CREATOR OWNER becomes in its permissions, from the token of the process that creates it, and in some sessions the
# default owner is the user's own account (the group always is one of the build PC's): ISO 20261212b carried the build PC's account as
# the owner of ProgramData\TheKOS, Program Files\KOS and the keys the build wrote, and the installed system's own checks (.NET runtime,
# KOS Engine's task) refused those folders. Nothing that already exists is changed (the image's Windows folders stay TrustedInstaller's),
# and only this process's token is: it ends with the build. Throws unless the token then says so.
function Set-BuildOwner {
    if (-not ('KosTokenOwner' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
public static class KosTokenOwner {
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetTokenInformation(IntPtr token, int infoClass, ref IntPtr sid, int length);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    // The default owner (TokenOwner) and primary group (TokenPrimaryGroup) of this process's token. Windows accepts only SIDs the token
    // already holds (the user, or a group it may own as): nothing is gained, only what new objects are stamped with changes.
    public static void Set(string owner, string group) { Put(4, owner); Put(5, group); }
    static void Put(int infoClass, string sid) {
        var s = new SecurityIdentifier(sid);
        var bytes = new byte[s.BinaryLength];
        s.GetBinaryForm(bytes, 0);
        IntPtr token;
        IntPtr mem = Marshal.AllocHGlobal(bytes.Length);
        try {
            Marshal.Copy(bytes, 0, mem, bytes.Length);
            if (!OpenProcessToken(GetCurrentProcess(), 0x0080 /* TOKEN_ADJUST_DEFAULT */, out token)) throw new Win32Exception();
            try { if (!SetTokenInformation(token, infoClass, ref mem, IntPtr.Size)) throw new Win32Exception(); }
            finally { CloseHandle(token); }
        } finally { Marshal.FreeHGlobal(mem); }
    }
}
'@
    }
    [KosTokenOwner]::Set('S-1-5-32-544', 'S-1-5-32-544')
    $owner = [Security.Principal.WindowsIdentity]::GetCurrent().Owner.Value
    if ($owner -ne 'S-1-5-32-544') { throw "This process creates files as $owner, not as the Administrators group: the image would carry that owner." }
}

# The build's last look at the mounted image before it is saved (the 'mark' stage, with the SOFTWARE hive loaded at $Software): nothing
# the build put there may name an account as owner, group or in its permissions (tests\image-owners.ps1, which check-release-iso.ps1
# runs on the ISO).
function Assert-ImageOwners([string]$Mount, [string]$Software) {
    . (Join-Path $PSScriptRoot '..\tests\image-owners.ps1')
    $bad = @(Find-ImageOwners -Root $Mount -Src (Join-Path $PSScriptRoot '..\src') -Software $Software -RegistryJson (Join-Path $PSScriptRoot '..\..\data\image\registry.json'))
    if ($bad) {
        throw "The image names an account of a build PC in $($bad.Count) place(s); a base that such a build already filled can't be used, start from a clean one:`n$(($bad | Select-Object -First 10) -join "`n")"
    }
}

# A line KOS Builder reads to split the log by stage and show progress: "##kos stage <id> start|done|skip|fail".
function Write-StageMark([string]$Id, [string]$What) { Write-Host "##kos stage $Id $What" }

# --- Build options (KOS Builder's choices; -Options "profile=basic,anticheat=on") ---------------------------------------------------
# Each option has a closed list of values (the first is the default) and is recorded in the image's HKLM\SOFTWARE\TheKOS: BuildOptions
# holds them all, and an option the image already reads writes its own value (Profile skips RunOnce's question, AntiCheatCompat is read
# by the Toolbox and KOS Engine). A default writes nothing of its own: the image behaves as it always did.
$script:OptionChoices = [ordered]@{
    profile   = @('ask', 'basic', 'advanced')
    anticheat = @('default', 'on', 'off')
    # Utilman at the sign-in screen replaced by cmd (a SYSTEM prompt without signing in): off unless chosen.
    utilman   = @('off', 'on')
}

# What the image reads and Generate-KosExpected assumes for every option: the defaults (the build every PC gets unless told otherwise).
$script:OptionDefaults = @{ KOS_UTILMAN = 'off' }

# "key=value" pairs (comma or semicolon separated) into an ordered table with every option, defaults filled; throws on an unknown key or value.
function ConvertTo-BuildOptions([string]$Text) {
    $o = [ordered]@{}
    foreach ($k in $script:OptionChoices.Keys) { $o[$k] = $script:OptionChoices[$k][0] }
    foreach ($pair in @($Text -split '[,;]' | ForEach-Object { $_.Trim() } | Where-Object { $_ })) {
        if ($pair -notmatch '^([a-z]+)=([a-z]+)$') { throw "Not an option: '$pair' (expected key=value)." }
        $k = $Matches[1]; $v = $Matches[2]
        if (-not $script:OptionChoices.Contains($k)) { throw "Unknown option: $k. Options: $($script:OptionChoices.Keys -join ', ')." }
        if ($v -cnotin $script:OptionChoices[$k]) { throw "Option ${k}: '$v' is not one of $($script:OptionChoices[$k] -join ', ')." }
        $o[$k] = $v
    }
    $o
}

# The options in one canonical line ("profile=basic;anticheat=default"), as recorded in the image and in the resume state.
function Format-BuildOptions($Options) { ($script:OptionChoices.Keys | ForEach-Object { "$_=$($Options[$_])" }) -join ';' }

# The values the options write under HKLM\SOFTWARE\TheKOS of the image: @(name, kind, value) each.
function Get-OptionValues($Options) {
    $v = @(, @('BuildOptions', 'String', (Format-BuildOptions $Options)))
    if ($Options.profile -ne 'ask') { $v += , @('Profile', 'String', $Options.profile) }
    if ($Options.anticheat -ne 'default') { $v += , @('AntiCheatCompat', 'DWord', $(if ($Options.anticheat -eq 'on') { 1 } else { 0 })) }
    # RunOnce's 80-misc turns Utilman into cmd only when this is 1.
    if ($Options.utilman -eq 'on') { $v += , @('Utilman', 'DWord', 1) }
    $v
}

# The build's 'mark' stage: writes the extras and the option values under $Key (HKLM:\KOS_SOFTWARE\TheKOS of the mounted image).
function Set-BuildMarks([string]$Key, [string]$Extras, $Options) {
    New-Item $Key -Force | Out-Null
    Set-ItemProperty $Key 'BuildExtras' $Extras
    # @(): with the defaults there is one value, and a lone @(name, kind, value) returned from a function is unrolled into its three strings
    foreach ($v in @(Get-OptionValues $Options)) { New-ItemProperty $Key -Name $v[0] -PropertyType $v[1] -Value $v[2] -Force | Out-Null }
}

# --- What the build removes from and writes into a Microsoft image (data\image: components.json, registry.json, autounattend.xml) ---
# Read from the checkout (repo\data\image): KOS Builder runs the engine only from a checkout its own user can change (Engine.Find), never a packaged copy.
$script:ImageData = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\data\image'))

# The registry.json entries of one hive ('SOFTWARE', 'SYSTEM', 'DEFAULTUSER' = Users\Default\NTUSER.DAT, 'USERLOGON' = each user at first
# sign-in, 'SETUP-SYSTEM' = boot.wim's Setup SYSTEM).
function Select-ImageValues($Entries, [string]$Hive) {
    # ForEach-Object first: ConvertFrom-Json inside @() hands the whole array over as one item, which a plain filter would let through
    @($Entries | ForEach-Object { $_ } | Where-Object { $_.hive -eq $Hive })
}

# Writes registry.json entries under $Root (a loaded hive, e.g. HKLM:\KOS_SOFTWARE): the key is created, the value gets its kind; the name ''
# is the key's default value. Many keys of an offline hive belong to TrustedInstaller and refuse Administrators, so keys are opened as a
# backup program does (SeRestorePrivilege, REG_OPTION_BACKUP_RESTORE): the write gets past their ACL without changing it.
function Set-ImageValues([string]$Root, $Entries) {
    if ($Root -notmatch '^(HKLM|HKCU):\\(.+)$') { throw "Root must be HKLM:\... or HKCU:\...: $Root" }
    $hive = $Matches[1]; $under = $Matches[2]
    Initialize-KosRegWriter
    $kinds = @{ dword = 4; qword = 11; string = 1; expandstring = 2; multistring = 7; binary = 3 }
    # the privileges only while these values are written: the build's later child processes must not inherit them
    [KosRegWriter]::Privileges($true)
    try {
    foreach ($e in @($Entries)) {
        $kind = $kinds[[string]$e.type]
        if (-not $kind) { throw "Unknown value type '$($e.type)' for $($e.key)\$($e.name)." }
        if ([string]::IsNullOrEmpty($e.key) -or $e.key.StartsWith('\') -or $e.key.Contains('..')) { throw "Bad key '$($e.key)'." }
        $bytes = switch ($e.type) {
            'dword' { [BitConverter]::GetBytes([uint32][int64]$e.value) }
            'qword' { [BitConverter]::GetBytes([uint64]$e.value) }
            'multistring' { [Text.Encoding]::Unicode.GetBytes((@($e.value) -join [char]0) + [char]0 + [char]0) }
            'binary' { [byte[]]@(for ($i = 0; $i -lt $e.value.Length; $i += 2) { [Convert]::ToByte($e.value.Substring($i, 2), 16) }) }
            default { [Text.Encoding]::Unicode.GetBytes([string]$e.value + [char]0) }
        }
        [KosRegWriter]::Set($hive -eq 'HKLM', "$under\$($e.key)", [string]$e.name, $kind, [byte[]]$bytes)
    }
    } finally { [KosRegWriter]::Privileges($false) }
}

# The CBS package keys (names under ...\Component Based Servicing\Packages) of the given families: every version, architecture and
# language of "<family>~31bf3856ad364e35~...". A family is matched whole: "X-Package" never takes "X-Package-Wrapper" or "X-WOW64-Package".
function Select-PackageKeys([string[]]$Names, [string[]]$Families) {
    $out = foreach ($f in $Families) {
        if ($f -notmatch '^[A-Za-z0-9.-]+$') { throw "Bad package family '$f'." }
        $Names | Where-Object { $_ -match ('^' + [regex]::Escape($f) + '~31bf3856ad364e35~(amd64|wow64|x86)~[A-Za-z-]*~[0-9.]+$') }
    }
    @($out | Sort-Object -Unique)
}

# Makes those packages removable in a loaded SOFTWARE hive ($Root, e.g. HKLM:\KOS_SOFTWARE): Microsoft's image hides them (Visibility 2)
# and lists the package that installed them under Owners, which makes DISM refuse /Remove-Package. Visibility becomes 1 and Owners is
# deleted (backup-mode writes: the keys belong to TrustedInstaller). Returns the package names.
# Only a loaded image hive (HKLM:\KOS_...) or a key under HKCU: never the running system's own servicing key.
function Unlock-ImagePackages([string]$Root, [string[]]$Families) {
    if ($Root -notmatch '^(HKLM):\\(KOS_[A-Z]+)$' -and $Root -notmatch '^(HKCU):\\(.+)$') { throw "Root must be a loaded image hive (HKLM:\KOS_...): $Root" }
    $drive = $Matches[1]; $machine = $drive -eq 'HKLM'
    $under = "$($Matches[2])\Microsoft\Windows\CurrentVersion\Component Based Servicing\Packages"
    Initialize-KosRegWriter
    # a hand-made base could make any key on the way a link elsewhere (the host's servicing key): each one, from the hive's root down to
    # every package key, is checked before anything is read or written through it
    $path = $Matches[2]
    foreach ($part in 'Microsoft\Windows\CurrentVersion\Component Based Servicing\Packages'.Split('\')) {
        $path += "\$part"
        if ([KosRegWriter]::IsLink($machine, $path)) { throw "$path is a registry link: refused." }
    }
    $names = Select-PackageKeys @(Get-ChildItem -LiteralPath "${drive}:\$under" | ForEach-Object PSChildName) $Families
    foreach ($n in $names) { if ([KosRegWriter]::IsLink($machine, "$under\$n")) { throw "$under\$n is a registry link: refused." } }
    [KosRegWriter]::Privileges($true)
    try {
        foreach ($n in $names) {
            # what installed it (the build log keeps it: the evidence of which parent each removed package belonged to)
            $owners = (Get-Item -LiteralPath "${drive}:\$under\$n\Owners" -ErrorAction SilentlyContinue).Property
            Write-Host "unlocked: $n (owners: $(@($owners) -join '; '))"
            [KosRegWriter]::Set($machine, "$under\$n", 'Visibility', 4, [BitConverter]::GetBytes([uint32]1))
            [void][KosRegWriter]::DeleteLeaf($machine, "$under\$n\Owners")
        }
    } finally { [KosRegWriter]::Privileges($false) }
    $names
}

# What every user gets at first sign-in (Active Setup imports it once per user): the image's 'USERLOGON' values and the per-user state
# KOS's own first-sign-in scripts leave (kos-expected.json's HKCU values and absent keys, which they apply to the first user only).
# A file association's UserChoice is left out: Windows hashes it with the user's SID, so a copied one is reset (associations for every
# user come from the image's default associations instead). Where both name a value, kos-expected (what KOS's scripts set last) wins.
function Get-UserDefaults($Logon, $Expected) {
    $out = [ordered]@{}
    foreach ($e in @($Expected.registry | ForEach-Object { $_ } | Where-Object { $_.root -eq 'HKCU' -and $_.key -notmatch '\\UserChoice$' -and -not $_.PSObject.Properties['ifKeyExists'] })) {
        $out["$($e.key)|$($e.name)".ToLowerInvariant()] = [pscustomobject]@{ key = $e.key; name = $e.name; type = $e.type; value = $e.data }
    }
    foreach ($e in @($Logon | ForEach-Object { $_ })) {
        $id = "$($e.key)|$($e.name)".ToLowerInvariant()
        if (-not $out.Contains($id)) { $out[$id] = [pscustomobject]@{ key = $e.key; name = $e.name; type = $e.type; value = $e.value } }
    }
    $keys = @($Expected.keysAbsent | ForEach-Object { $_ } | Where-Object { $_.root -eq 'HKCU' } | ForEach-Object { [pscustomobject]@{ key = $_.key; name = ''; type = 'keyabsent'; value = $null } })
    @($keys) + @($out.Values)
}

# Writes per-user entries (Get-UserDefaults) into the default profile's hive loaded at $Root (HKLM:\KOS_DEFAULTUSER): every new profile
# starts as a copy of it, so a user gets them at profile creation, before anything runs with their token. HKCU\Software\Policies is not
# writable by a standard user's token, so only Software\Classes (UsrClass.dat, not part of the default profile) is left to Active Setup.
function Set-DefaultProfileValues([string]$Root, $Entries) {
    if ($Root -notmatch '^HKLM:\\KOS_DEFAULTUSER$' -and $Root -notmatch '^HKCU:\\.+') { throw "Root must be the loaded default profile hive: $Root" }
    $kinds = @{ sz = 'string'; string = 'string'; dword = 'dword'; binary = 'binary' }
    $null = $Root -match '^(HKLM|HKCU):\\(.+)$'; $machine = $Matches[1] -eq 'HKLM'; $under = $Matches[2]
    Initialize-KosRegWriter
    # a hand-made base could put a registry link on the way (the deletes and backup-mode writes would follow it out of the hive): every
    # key from the hive's root down to each entry's key is checked first
    foreach ($e in @($Entries)) {
        if ([string]::IsNullOrEmpty($e.key) -or $e.key.StartsWith('\') -or $e.key.Contains('..')) { throw "Bad key '$($e.key)'." }
        $path = $under
        foreach ($part in $e.key.Split('\')) {
            $path += "\$part"
            $state = [KosRegWriter]::LinkState($machine, $path)
            if ($state -eq 1) { throw "$path is a registry link: refused." }
            if ($state -eq -1) { break }
        }
    }
    [KosRegWriter]::Privileges($true)
    try { foreach ($e in @($Entries) | Where-Object type -eq 'keyabsent') { [void][KosRegWriter]::DeleteTree($machine, "$under\$($e.key)") } }
    finally { [KosRegWriter]::Privileges($false) }
    foreach ($e in @($Entries) | Where-Object type -eq 'absent') {
        $k = Get-Item -LiteralPath "$Root\$($e.key)" -ErrorAction SilentlyContinue   # missing key: nothing to delete
        if ($k -and $k.GetValueNames() -contains $e.name) { Remove-ItemProperty -LiteralPath "$Root\$($e.key)" -Name $e.name -Force -ErrorAction Stop }
    }
    $set = foreach ($e in @($Entries) | Where-Object { $_.type -notin 'absent', 'keyabsent' }) {
        if (-not $kinds[[string]$e.type]) { throw "Unknown first-sign-in value type '$($e.type)' for $($e.key)\$($e.name)." }
        [pscustomobject]@{ key = $e.key; name = $e.name; type = $kinds[[string]$e.type]; value = $e.value }
    }
    Set-ImageValues $Root @($set)
}

# Per-user entries as a .reg file for HKEY_CURRENT_USER only (every section is written as [HKEY_CURRENT_USER\...]: the file is imported
# by each user at first sign-in through Active Setup; only Software\Classes goes there). Kinds: dword, string/sz, binary (hex), absent (the value deleted) and keyabsent (the
# key deleted, written before the values).
function ConvertTo-UserRegFile($Entries) {
    $sb = New-Object Text.StringBuilder
    [void]$sb.AppendLine('Windows Registry Editor Version 5.00')
    # a line break or NUL would start a line of its own in the file (a [HKEY_LOCAL_MACHINE\...] section, imported by an administrator)
    foreach ($e in @($Entries)) { if ("$($e.key)|$($e.name)|$($e.value)" -match "[`r`n`0]") { throw "A first-sign-in value has a line break or NUL: $($e.key)\$($e.name)." } }
    foreach ($e in @($Entries)) { if ([string]::IsNullOrEmpty($e.key) -or $e.key.StartsWith('\') -or $e.key.Contains('..') -or $e.key.Contains(']')) { throw "Bad key '$($e.key)'." } }
    foreach ($e in @($Entries) | Where-Object type -eq 'keyabsent') { [void]$sb.AppendLine().AppendLine("[-HKEY_CURRENT_USER\$($e.key)]") }
    foreach ($g in @($Entries) | Where-Object type -ne 'keyabsent' | Group-Object { $_.key }) {
        [void]$sb.AppendLine().AppendLine("[HKEY_CURRENT_USER\$($g.Name)]")
        foreach ($e in $g.Group) {
            $name = if ([string]::IsNullOrEmpty($e.name)) { '@' } else { '"' + ($e.name -replace '\\', '\\' -replace '"', '\"') + '"' }
            $data = switch ($e.type) {
                'dword' { 'dword:{0:x8}' -f [uint32][int64]$e.value }
                { $_ -in 'string', 'sz' } { '"' + ([string]$e.value -replace '\\', '\\' -replace '"', '\"') + '"' }
                'binary' {
                    if ([string]$e.value -notmatch '^([0-9a-fA-F]{2})*$') { throw "Not hex: $($e.key)\$($e.name)." }
                    'hex:' + ((([string]$e.value) -split '(..)' | Where-Object { $_ }) -join ',').ToLowerInvariant()
                }
                'absent' { '-' }
                default { throw "A first-sign-in value of type '$($e.type)' is not supported ($($e.key)\$($e.name))." }
            }
            [void]$sb.AppendLine("$name=$data")
        }
    }
    $sb.ToString()
}

function Initialize-KosRegWriter {
    if ('KosRegWriter' -as [type]) { return }
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class KosRegWriter
{
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegCreateKeyEx(UIntPtr hKey, string subKey, int reserved, string cls, int options, int sam, IntPtr security, out UIntPtr result, out int disposition);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegSetValueEx(UIntPtr hKey, string name, int reserved, int type, byte[] data, int size);
    [DllImport("advapi32.dll")] static extern int RegCloseKey(UIntPtr hKey);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string system, string name, out long luid);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref Privilege state, int length, IntPtr previous, IntPtr returned);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct Privilege { public int Count; public long Luid; public int Attributes; }

    static void Adjust(string name, bool on)
    {
        IntPtr token; long luid;
        if (!OpenProcessToken(GetCurrentProcess(), 0x28, out token)) throw new InvalidOperationException("The process token could not be opened.");
        try
        {
            if (!LookupPrivilegeValue(null, name, out luid)) throw new InvalidOperationException(name + " could not be looked up.");
            var p = new Privilege { Count = 1, Luid = luid, Attributes = on ? 2 : 0 };
            if (!AdjustTokenPrivileges(token, false, ref p, 0, IntPtr.Zero, IntPtr.Zero) || Marshal.GetLastWin32Error() != 0)
                throw new InvalidOperationException(name + " could not be " + (on ? "enabled (run as administrator)." : "turned off."));
        }
        finally { CloseHandle(token); }
    }

    /// <summary>SeRestorePrivilege and SeBackupPrivilege on (before writing) or off (after).</summary>
    public static void Privileges(bool on) { Adjust("SeRestorePrivilege", on); Adjust("SeBackupPrivilege", on); }

    public static void Set(bool machine, string key, string name, int type, byte[] data)
    {
        UIntPtr root = machine ? new UIntPtr(0x80000002u) : new UIntPtr(0x80000001u), h; int disposition;
        // REG_OPTION_BACKUP_RESTORE (4): opened with the privileges above, not the key's ACL; KEY_SET_VALUE | KEY_CREATE_SUB_KEY
        int rc = RegCreateKeyEx(root, key, 0, null, 4, 0x6, IntPtr.Zero, out h, out disposition);
        if (rc != 0) throw new InvalidOperationException("Could not open " + key + " (" + rc + ").");
        try
        {
            rc = RegSetValueEx(h, name, 0, type, data, data.Length);
            if (rc != 0) throw new InvalidOperationException("Could not write " + key + "\\" + name + " (" + rc + ").");
        }
        finally { RegCloseKey(h); }
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegOpenKeyEx(UIntPtr hKey, string subKey, int options, int sam, out UIntPtr result);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegQueryValueEx(UIntPtr hKey, string name, IntPtr reserved, out int type, IntPtr data, IntPtr size);

    /// <summary>True when the key itself (not what it points to) is a registry link (a REG_LINK SymbolicLinkValue).</summary>
    public static bool IsLink(bool machine, string key)
    {
        UIntPtr root = machine ? new UIntPtr(0x80000002u) : new UIntPtr(0x80000001u), h;
        int rc = RegOpenKeyEx(root, key, 8, 0x1, out h);   // REG_OPTION_OPEN_LINK, KEY_QUERY_VALUE
        if (rc != 0) throw new InvalidOperationException("Could not open " + key + " (" + rc + ").");
        try { int type; return RegQueryValueEx(h, "SymbolicLinkValue", IntPtr.Zero, out type, IntPtr.Zero, IntPtr.Zero) == 0 && type == 6; }
        finally { RegCloseKey(h); }
    }

    /// <summary>-1 when the key isn't there, 1 when it is a registry link itself, 0 otherwise; any other failure to open it throws.</summary>
    public static int LinkState(bool machine, string key)
    {
        UIntPtr root = machine ? new UIntPtr(0x80000002u) : new UIntPtr(0x80000001u), h;
        int rc = RegOpenKeyEx(root, key, 8, 0x1, out h);   // REG_OPTION_OPEN_LINK, KEY_QUERY_VALUE
        if (rc == 2) return -1;
        if (rc != 0) throw new InvalidOperationException("Could not open " + key + " (" + rc + ").");
        try { int type; return RegQueryValueEx(h, "SymbolicLinkValue", IntPtr.Zero, out type, IntPtr.Zero, IntPtr.Zero) == 0 && type == 6 ? 1 : 0; }
        finally { RegCloseKey(h); }
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegEnumKeyEx(UIntPtr hKey, int index, System.Text.StringBuilder name, ref int nameLength, IntPtr reserved, IntPtr cls, IntPtr clsLength, IntPtr lastWrite);

    /// <summary>Deletes a key and everything under it without following a registry link anywhere in it (a link is deleted itself).
    /// False when the key wasn't there. Needs the privileges above for keys whose ACL refuses the caller.</summary>
    public static bool DeleteTree(bool machine, string key)
    {
        UIntPtr root = machine ? new UIntPtr(0x80000002u) : new UIntPtr(0x80000001u), h;
        // backup/restore semantics (4) and REG_OPTION_OPEN_LINK (8); DELETE | KEY_ENUMERATE_SUB_KEYS | KEY_QUERY_VALUE
        int rc = RegOpenKeyEx(root, key, 4 | 8, 0x10000 | 0x8 | 0x1, out h);
        if (rc == 2) return false;
        if (rc != 0) throw new InvalidOperationException("Could not open " + key + " (" + rc + ").");
        try
        {
            int type;
            bool link = RegQueryValueEx(h, "SymbolicLinkValue", IntPtr.Zero, out type, IntPtr.Zero, IntPtr.Zero) == 0 && type == 6;
            if (!link)
            {
                var names = new System.Collections.Generic.List<string>();
                for (int i = 0; ; i++)
                {
                    var sb = new System.Text.StringBuilder(512); int len = sb.Capacity;
                    rc = RegEnumKeyEx(h, i, sb, ref len, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                    if (rc == 259) break;   // ERROR_NO_MORE_ITEMS
                    if (rc != 0) throw new InvalidOperationException("Could not list " + key + " (" + rc + ").");
                    names.Add(sb.ToString());
                }
                foreach (var n in names) DeleteTree(machine, key + "\\" + n);
            }
            int st = NtDeleteKey(h);
            if (st != 0) throw new InvalidOperationException("Could not delete " + key + " (0x" + st.ToString("X8") + ").");
            return true;
        }
        finally { RegCloseKey(h); }
    }

    [DllImport("ntdll.dll")] static extern int NtDeleteKey(UIntPtr hKey);

    /// <summary>Deletes one key past its ACL (privileges above); a key with subkeys is refused by the kernel. False when it wasn't there.</summary>
    public static bool DeleteLeaf(bool machine, string key)
    {
        UIntPtr root = machine ? new UIntPtr(0x80000002u) : new UIntPtr(0x80000001u), h; int disposition;
        // DELETE, backup/restore semantics (4) and REG_OPTION_OPEN_LINK (8): a registry link is opened (and deleted) itself, never
        // its target; a key that didn't exist is created here and deleted again below
        int rc = RegCreateKeyEx(root, key, 0, null, 4 | 8, 0x10000, IntPtr.Zero, out h, out disposition);
        if (rc != 0) throw new InvalidOperationException("Could not open " + key + " (" + rc + ").");
        try
        {
            int st = NtDeleteKey(h);
            if (st != 0) throw new InvalidOperationException("Could not delete " + key + " (0x" + st.ToString("X8") + ").");
            return disposition == 2;   // REG_OPENED_EXISTING_KEY
        }
        finally { RegCloseKey(h); }
    }
}
'@
}

# --- State of a whole build (T or R), to resume it from the stage that stopped -----------------------------------------------------
# The file lists the stages done and, after each one, a stamp of what the build works on: the DISM mount (its id changes with every
# mount), install.wim/esd, boot.wim and the ISO (size and time). Resuming needs the same paths, kind and extras and an unchanged stamp:
# an image mounted again, or one of those files changed by hand or by a stage that failed half-way, refuses to resume. What a failed
# install step changed inside the mounted image is not in the stamp: resuming runs that step again on top of it (the steps delete,
# copy and set values, so running one twice gives the same result).

# The DISM mount at $MountDir: the key DISM keeps for each mounted image (a new name for every mount), or '' when nothing is mounted there.
$script:MountIdReader = {
    param([string]$MountDir)
    $full = [IO.Path]::GetFullPath($MountDir).TrimEnd('\')
    foreach ($k in Get-ChildItem 'HKLM:\SOFTWARE\Microsoft\WIMMount\Mounted Images' -ErrorAction SilentlyContinue) {
        $path = (Get-ItemProperty -LiteralPath $k.PSPath -ErrorAction SilentlyContinue).'Mount Path'
        if ($path -and $path.TrimEnd('\') -eq $full) { return $k.PSChildName }
    }
    ''
}

function Get-FileStamp([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return '-' }
    $f = Get-Item -LiteralPath $Path -Force
    '{0}@{1}' -f $f.Length, $f.LastWriteTimeUtc.Ticks
}

function Get-BuildStamp([string]$IsoDir, [string]$MountDir, [string]$OutIso) {
    @(
        "mount=$(& $script:MountIdReader $MountDir)",
        "wim=$(Get-FileStamp (Join-Path $IsoDir 'sources\install.wim'))",
        "esd=$(Get-FileStamp (Join-Path $IsoDir 'sources\install.esd'))",
        "boot=$(Get-FileStamp (Join-Path $IsoDir 'sources\boot.wim'))",
        "iso=$(Get-FileStamp $OutIso)"
    ) -join ';'
}

function New-BuildState([string]$Kind, [string]$IsoDir, [string]$MountDir, [string]$OutIso, [string[]]$Extras, [string]$Options = '') {
    [pscustomobject]@{ version = 1; kind = $Kind; isoDir = $IsoDir; mountDir = $MountDir; outIso = $OutIso; extras = @($Extras); options = $Options; done = @(); stamp = '' }
}

function Read-BuildState([string]$File) {
    if (-not (Test-Path -LiteralPath $File -PathType Leaf)) { return $null }
    $s = Get-Content -Raw -LiteralPath $File | ConvertFrom-Json
    if ($s.version -ne 1) { throw "The build state $File has an unknown version ($($s.version))." }
    $s.done = @($s.done | Where-Object { $_ })
    $s.extras = @($s.extras | Where-Object { $_ })
    $s
}

function Save-BuildState($State, [string]$File) {
    $tmp = "$File.tmp"
    [IO.File]::WriteAllText($tmp, ($State | ConvertTo-Json -Depth 4), (New-Object Text.UTF8Encoding $false))
    Move-Item -LiteralPath $tmp -Destination $File -Force
}

# The state to resume, checked against this build; throws with the reason when it can't be resumed.
function Resolve-Resume([string]$File, [string]$Kind, [string]$IsoDir, [string]$MountDir, [string]$OutIso, [string[]]$Extras, [bool]$ExtrasGiven, [string]$Options = '', [bool]$OptionsGiven = $false) {
    $s = Read-BuildState $File
    if (-not $s) { throw "There is no stopped build to resume ($File)." }
    foreach ($p in @(@('kind', $Kind), @('isoDir', $IsoDir), @('mountDir', $MountDir), @('outIso', $OutIso))) {
        if ($s.($p[0]) -ne $p[1]) { throw "The stopped build used another $($p[0]) ($($s.($p[0])), now $($p[1])): start a new build." }
    }
    if ($ExtrasGiven -and ((@($Extras) | Sort-Object) -join ',') -ne ((@($s.extras) | Sort-Object) -join ',')) {
        throw "The stopped build used other extras ($($s.extras -join ', ')): resume without -Extras or start a new build."
    }
    # The options are what the build records in the image: a resume with others would record what the stopped build never applied.
    if ($OptionsGiven -and $Options -ne "$($s.options)") {
        throw "The stopped build used other options ($($s.options)): resume with those same options (in KOS Builder, choose them again) or start a new build."
    }
    $now = Get-BuildStamp $IsoDir $MountDir $OutIso
    if ($s.stamp -ne $now) { throw "What the build works on changed since it stopped (was $($s.stamp), now $now): start a new build." }
    $s
}

# Runs one stage of a whole build: skipped when the state says it's done, marked and recorded otherwise.
function Invoke-Stage([string]$Id, [scriptblock]$Body) {
    if ($script:State.done -contains $Id) { Write-StageMark $Id 'skip'; return }
    Write-StageMark $Id 'start'
    try { & $Body }
    catch { Write-StageMark $Id 'fail'; throw }
    $script:State.done = @($script:State.done) + $Id
    $script:State.stamp = Get-BuildStamp $script:State.isoDir $script:State.mountDir $script:State.outIso
    Save-BuildState $script:State $script:StateFile
    Write-StageMark $Id 'done'
}
