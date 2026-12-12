# What a KOS image must not carry: an ACCOUNT (a SID S-1-5-21-...) as the owner of, or in the permissions of, what the build put in it.
# An image has no accounts yet, so such a SID is always the build PC's user: Windows gives a new file, folder or registry key the owner
# of the process that creates it (build-lib.ps1, Set-BuildOwner). ISO 20261212b had it on ProgramData\TheKOS and Program Files\KOS, and
# the installed system's own checks (.NET runtime, KOS Engine's task) refuse a KOS folder that SYSTEM or Administrators doesn't own.
# Dot-sourced by the build (build-lib.ps1, Assert-ImageOwners) and by check-release-iso.ps1; it only reads.
#
# Find-ImageOwners -Root <mounted image> [-Src <image\src of the checkout>] [-Software <HKLM:\loaded SOFTWARE hive>]
# returns one line per finding (nothing = clean). Looked at:
#   ProgramData\TheKOS and Program Files\KOS, everything in them: the owner must be SYSTEM or Administrators, no account in the permissions
#     (a missing folder is a finding: it is not a KOS image);
#   the files directly in Windows\ and every path -Src has, where the image has it: no account as owner or in the permissions
#     (Windows' own folders, owned by TrustedInstaller, pass);
#   the SOFTWARE hive's TheKOS and Policies keys, with their subkeys: the same.
# Not looked at: the rest of the image (the build's owner is one setting of one process, so these places stand for it), the other hives,
# and the subkeys an administrator can't open (Windows' own, in an offline hive).

function Get-OwnerProblems($Security, [string[]]$Owners) {
    $sid = [Security.Principal.SecurityIdentifier]
    $owner = $Security.GetOwner($sid).Value
    if ($owner -like 'S-1-5-21-*' -or ($Owners -and $owner -notin $Owners)) { "owner $owner" }
    $Security.GetAccessRules($true, $true, $sid) | ForEach-Object { $_.IdentityReference.Value } | Where-Object { $_ -like 'S-1-5-21-*' } | Sort-Object -Unique | ForEach-Object { "a permission for $_" }
}

function Find-ImageOwners {
    param([Parameter(Mandatory)][string]$Root, [string]$Src, [string]$Software)
    $ErrorActionPreference = 'Stop' # a folder or key that can't be listed ends the check: never a pass
    $Root =[IO.Path]::GetFullPath($Root).TrimEnd('\')
    $seen = @{}
    $look = {
        param([string]$Path, [string[]]$Owners)
        if ($seen[$Path]) { return }
        $seen[$Path] = $true
        try { $problems = @(Get-OwnerProblems (Get-Acl -LiteralPath $Path) $Owners) } catch { $problems = @("not read ($($_.Exception.Message))") }
        foreach ($p in $problems) { "$($Path.Substring($Root.Length)): $p" }
    }
    foreach ($tree in 'ProgramData\TheKOS', 'Program Files\KOS') {
        $top = Join-Path $Root $tree
        if (-not (Test-Path -LiteralPath $top -PathType Container)) { "\${tree}: not in the image"; continue }
        # folder by folder, never into a link (Get-ChildItem -Recurse of Windows PowerShell follows them)
        $dirs = New-Object System.Collections.Generic.Stack[string]
        $dirs.Push($top)
        & $look $top 'S-1-5-18', 'S-1-5-32-544'
        while ($dirs.Count) {
            foreach ($item in Get-ChildItem -LiteralPath $dirs.Pop() -Force) {
                & $look $item.FullName 'S-1-5-18', 'S-1-5-32-544'
                if ($item.PSIsContainer -and -not ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { $dirs.Push($item.FullName) }
            }
        }
    }
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $Root 'Windows') -File -Force) { & $look $file.FullName }
    if ($Src) {
        $from = [IO.Path]::GetFullPath($Src).TrimEnd('\')
        foreach ($item in Get-ChildItem -LiteralPath $from -Recurse -Force) {
            $path = $Root + $item.FullName.Substring($from.Length)
            if (Test-Path -LiteralPath $path) { & $look $path }
        }
    }
    if ($Software) {
        $hive = (Get-Item -LiteralPath $Software).Name.Length
        foreach ($name in 'TheKOS', 'Policies') {
            if (-not (Test-Path -LiteralPath "$Software\$name")) { continue }
            # the key objects, not Get-Acl: Get-Acl -LiteralPath doesn't find registry paths in Windows PowerShell
            # a subkey that refuses Administrators is passed over (an offline hive has them); the build's own keys inherit rights that let it in
            foreach ($key in @(Get-Item -LiteralPath "$Software\$name") + @(Get-ChildItem -LiteralPath "$Software\$name" -Recurse -ErrorAction SilentlyContinue)) {
                try { $problems = @(Get-OwnerProblems $key.GetAccessControl('Owner, Access')) } catch { $problems = @("not read ($($_.Exception.Message))") }
                foreach ($p in $problems) { "registry SOFTWARE$($key.Name.Substring($hive)): $p" }
                $key.Close()
            }
        }
    }
}
