# What a KOS image must not carry: an ACCOUNT of the build PC (a SID S-1-5-21-..., or S-1-12-1-... of an Entra ID user) as the owner,
# the primary group or in the permissions of what the build put in it. An image has no accounts yet, so such a SID is always the build
# PC's: Windows gives a new file, folder or registry key the owner and group of the process that creates it (build-lib.ps1,
# Set-BuildOwner). ISO 20261212b had it on ProgramData\TheKOS and Program Files\KOS, and the installed system's own checks (.NET runtime,
# KOS Engine's task) refuse a KOS folder that SYSTEM or Administrators doesn't own.
# Dot-sourced by the build (build-lib.ps1, Assert-ImageOwners) and by check-release-iso.ps1; it only reads.
#
# Find-ImageOwners -Root <mounted image> [-Src <image\src of the checkout>] [-Software <HKLM:\loaded SOFTWARE hive>
#                  [-RegistryJson <data\image\registry.json of the checkout>]]
# returns one line per finding (nothing = clean). Looked at:
#   ProgramData\TheKOS and Program Files\KOS, everything in them: the owner must be SYSTEM or Administrators, no account as group or in
#     the permissions (a missing folder is a finding: it is not a KOS image);
#   the files directly in Windows\ and every path -Src has, where the image has it: no account as owner or in the permissions
#     (Windows' own folders, owned by TrustedInstaller, pass);
#   a link (junction, symbolic link) at any of those paths is a finding and is not read: its permissions would be its target's;
#   the SOFTWARE hive: the TheKOS key with its subkeys (owner, group, permissions), and the Policies and Classes\KOS.Video.File keys with
#     their subkeys and every key
#     -RegistryJson writes there with the keys above it (owner, permissions).
# The group is looked at only in what is KOS's alone (the two folders, the TheKOS key): Microsoft's own files carry the group of the
# machine that made them (Windows\Professional.xml of the 26H2 base has an S-1-5-21-...-513 that is no build PC of KOS).
# Not looked at: the rest of the image and of the hive, and the other hives (SYSTEM, the default profile): the build's owner is one
# setting of one process, so these places stand for the rest. A registry key an administrator can't open is passed over (Windows' own,
# in an offline hive), except under TheKOS, where it is a finding.

function Get-OwnerProblems($Security, [string[]]$Owners, [switch]$Group) {
    $sid = [Security.Principal.SecurityIdentifier]
    $account = '^S-1-(5-21|12-1)-'
    $owner = $Security.GetOwner($sid).Value
    if ($owner -match $account -or ($Owners -and $owner -notin $Owners)) { "owner $owner" }
    $primary = $Security.GetGroup($sid).Value
    if ($Group -and $primary -match $account) { "group $primary" }
    $Security.GetAccessRules($true, $true, $sid) | ForEach-Object { $_.IdentityReference.Value } | Where-Object { $_ -match $account } | Sort-Object -Unique | ForEach-Object { "a permission for $_" }
}

function Find-ImageOwners {
    param([Parameter(Mandatory)][string]$Root, [string]$Src, [string]$Software, [string]$RegistryJson)
    $ErrorActionPreference = 'Stop' # a folder that can't be listed ends the check: never a pass
    $Root = [IO.Path]::GetFullPath($Root).TrimEnd('\')
    $seen = @{}
    # one path, once: a link is a finding and is not read
    # A junction or symbolic link. Not every reparse point: the files of a DISM-mounted image are reparse points of the mount itself.
    $isLink = {
        param([string]$Path)
        if (-not ([IO.File]::GetAttributes($Path) -band [IO.FileAttributes]::ReparsePoint)) { return $false }
        (Get-Item -LiteralPath $Path -Force).LinkType -in 'Junction', 'SymbolicLink'
    }
    $look = {
        param([string]$Path, [string[]]$Owners)
        if ($seen.ContainsKey($Path)) { return }
        $seen[$Path] = $true
        if (& $isLink $Path) { "$($Path.Substring($Root.Length)): a link"; return }
        # with a list of owners: a path inside a KOS folder
        try { $problems = @(Get-OwnerProblems (Get-Acl -LiteralPath $Path) $Owners -Group:([bool]$Owners)) } catch { $problems = @("not read ($($_.Exception.Message))") }
        foreach ($p in $problems) { "$($Path.Substring($Root.Length)): $p" }
    }
    foreach ($tree in 'ProgramData\TheKOS', 'Program Files\KOS') {
        $top = Join-Path $Root $tree
        if (-not (Test-Path -LiteralPath $top -PathType Container)) { "\${tree}: not in the image"; continue }
        $parent = Split-Path $top
        & $look $parent
        & $look $top 'S-1-5-18', 'S-1-5-32-544'
        if ((& $isLink $parent) -or (& $isLink $top)) { continue }
        # folder by folder, never into a link (Get-ChildItem -Recurse of Windows PowerShell follows them)
        $dirs = New-Object System.Collections.Generic.Stack[string]
        $dirs.Push($top)
        while ($dirs.Count) {
            foreach ($item in Get-ChildItem -LiteralPath $dirs.Pop() -Force) {
                & $look $item.FullName 'S-1-5-18', 'S-1-5-32-544'
                if ($item.PSIsContainer -and -not (& $isLink $item.FullName)) { $dirs.Push($item.FullName) }
            }
        }
    }
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $Root 'Windows') -File -Force) { & $look $file.FullName }
    if ($Src) {
        $from = [IO.Path]::GetFullPath($Src).TrimEnd('\')
        # top-down, so a link in the image is met (and reported) before anything below it is asked for through it
        $below = New-Object System.Collections.Generic.Queue[string]
        $below.Enqueue('')
        while ($below.Count) {
            $rel = $below.Dequeue()
            foreach ($item in Get-ChildItem -LiteralPath ($from + $rel) -Force) {
                $path = "$Root$rel\$($item.Name)"
                if (-not (Test-Path -LiteralPath $path)) { continue }
                & $look $path
                if ($item.PSIsContainer -and -not (& $isLink $path)) { $below.Enqueue("$rel\$($item.Name)") }
            }
        }
    }
    if ($Software) {
        $hive = (Get-Item -LiteralPath $Software).Name.Length
        $keys = @{}
        $lookKey = {
            param($Key)
            $name = $Key.Name.Substring($hive)
            if ($keys.ContainsKey($name)) { $Key.Close(); return }
            $keys[$name] = $true
            try { $problems = @(Get-OwnerProblems $Key.GetAccessControl('Owner, Group, Access') -Group:("$name\" -like '\TheKOS\*')) } catch { $problems = @("not read ($($_.Exception.Message))") }
            $Key.Close()
            foreach ($p in $problems) { "registry SOFTWARE${name}: $p" }
        }
        foreach ($name in 'TheKOS', 'Policies', 'Classes\KOS.Video.File') {
            if (-not (Test-Path -LiteralPath "$Software\$name")) { continue }
            # the key objects, not Get-Acl: Get-Acl -LiteralPath doesn't find registry paths in Windows PowerShell
            & $lookKey (Get-Item -LiteralPath "$Software\$name")
            $refused = @()
            foreach ($key in Get-ChildItem -LiteralPath "$Software\$name" -Recurse -ErrorAction SilentlyContinue -ErrorVariable refused) { & $lookKey $key }
            if ($name -eq 'TheKOS') { foreach ($e in $refused) { "registry SOFTWARE\TheKOS: a subkey was not read ($($e.Exception.Message))" } }
        }
        if ($RegistryJson) {
            $entries = Get-Content -Raw -LiteralPath $RegistryJson -Encoding UTF8 | ConvertFrom-Json
            foreach ($entry in $entries) {
                if ($entry.hive -ne 'SOFTWARE') { continue }
                $path = $Software
                foreach ($part in ([string]$entry.key).Split('\')) {
                    $path += "\$part"
                    # missing: an option that wasn't chosen, or a key below one Administrators can't open
                    $item = Get-Item -LiteralPath $path -ErrorAction SilentlyContinue
                    if (-not $item) { break }
                    & $lookKey $item
                }
            }
        }
    }
}
