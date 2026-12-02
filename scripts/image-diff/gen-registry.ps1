# One-off: builds data\image\registry.json from the image diff (D:\kosbuild\p4\diff\report) and the preset's tweak list.
$ErrorActionPreference = 'Stop'
$rep = 'D:\kosbuild\p4\diff\report'
$hiveOf = @{ 'SOFTWARE' = 'SOFTWARE'; 'SYSTEM' = 'SYSTEM'; 'NTUSER' = 'DEFAULTUSER'; 'BOOT-SYSTEM' = 'SETUP-SYSTEM' }
function Parse-Value([string]$raw) {
    if ($raw -match '^dword:([0-9a-f]{8})$') { return @("dword", [long][uint32]::Parse($Matches[1], "HexNumber")) }
    if ($raw -match '^"(.*)"$') { return @('string', ($Matches[1] -replace '\\\\', '\' -replace '\\"', '"')) }
    if ($raw -match '^hex\(b\):(.*)$') { $b = $Matches[1] -split ',' | ForEach-Object { [Convert]::ToByte($_, 16) }; return @('qword', [BitConverter]::ToUInt64([byte[]]$b, 0)) }
    if ($raw -match '^hex\(2\):(.*)$') { $b = [byte[]]($Matches[1] -split ',' | ForEach-Object { [Convert]::ToByte($_, 16) }); return @('expandstring', [Text.Encoding]::Unicode.GetString($b).TrimEnd([char]0)) }
    if ($raw -match '^hex\(7\):(.*)$') { $b = [byte[]]($Matches[1] -split ',' | ForEach-Object { [Convert]::ToByte($_, 16) }); return @('multistring', @([Text.Encoding]::Unicode.GetString($b).TrimEnd([char]0) -split [char]0)) }
    if ($raw -match '^hex:(.*)$') { return @('binary', ($Matches[1] -replace ',', '')) }
    throw "unknown value $raw"
}
$out = New-Object System.Collections.Generic.List[object]
$seen = @{}
function Add($hive, $key, $name, $type, $value, $source) {
    $id = "$hive|$key|$name".ToLowerInvariant()
    if ($seen.ContainsKey($id)) { return }
    $seen[$id] = 1
    $e = [ordered]@{ hive = $hive; key = $key; name = $name; type = $type; value = $value; source = $source }
    # Defender's policy values only in a build where Defender is removed: a Disabled build keeps Defender and its protections
    if ($key -match '(^|\\)Windows Defender' -or $key -match 'Autologger\\DefenderApiLogger$') { $e.only = 'defender=removed' }
    $out.Add($e)
}
foreach ($line in Get-Content "$rep\tweaks-map.txt") {
    if ($line -like '*NO DIFF') { continue }
    $src = ($line -split '  ->  ')[0]
    foreach ($hit in (($line -split '  ->  ', 2)[1] -split '  \|\|  ')) {
        if ($hit -notmatch '^(\S+) ([+~]) (.*?)\|(@|"(?:[^"\\]|\\.)*") = (.*?)(   \(raw: .*\))?$') { continue }
        $h = $Matches[1]; if (-not $hiveOf.ContainsKey($h)) { continue }
        $key = $Matches[3]; $name = if ($Matches[4] -eq '@') { '' } else { $Matches[4].Trim('"') -replace '\\\\', '\' }
        $t, $v = Parse-Value $Matches[5]
        if ($h -eq 'BOOT-SYSTEM') { continue }   # boot.wim copies of tweaks: only Setup's own checks matter there (below)
        if ($h -eq 'SOFTWARE' -and $key -match '\\InProcServer32$') { continue }   # WinPE X: paths, not a tweak
        Add $hiveOf[$h] $key $name $t $v $src.Trim()
    }
}
# Setup checks NTLite turned off in boot.wim's Setup image (it installs on PCs and VMs without TPM 2.0 or Secure Boot)
foreach ($line in Get-Content "$rep\reg-BOOT-SYSTEM.txt" | Where-Object { $_ -match '^\+ Setup\\(LabConfig|MoSetup)\|"' }) {
    $null = $line -match '^\+ (.*?)\|"(.*)" = (.*)$'; $t, $v = Parse-Value $Matches[3]
    Add 'SETUP-SYSTEM' $Matches[1] $Matches[2] $t $v 'Setup | LabConfig'
}
# services: the preset names them "Service\Service"
Add 'SYSTEM' 'ControlSet001\Services\UsoSvc' 'Start' 'dword' 3 'services | UsoSvc\UsoSvc'
Add 'SYSTEM' 'ControlSet001\Services\WaaSMedicSvc' 'Start' 'dword' 4 'services | WaaSMedicSvc\WaaSMedicSvc'
Add 'SYSTEM' 'ControlSet001\Services\wuauserv' 'Start' 'dword' 4 'services | wuauserv\wuauserv'
# what NTLite's setup-time scripts wrote (NTLRunMachine.cmd for the machine, NTLRunUser.cmd for each user: here into the default user)
Add 'SOFTWARE' 'Microsoft\.NETFramework' 'OnlyUseLatestCLR' 'dword' 0 'Servicing | .NETFramework\OnlyUseLatestCLR'
Add 'SOFTWARE' 'WOW6432Node\Microsoft\.NETFramework' 'OnlyUseLatestCLR' 'dword' 0 'Servicing | .NETFramework\OnlyUseLatestCLR'
Add 'SOFTWARE' 'Microsoft\Windows\CurrentVersion\SmartGlass' 'BluetoothPolicy' 'dword' 0 'System | SmartGlass\BluetoothPolicy'
Add 'SOFTWARE' 'Microsoft\Windows\CurrentVersion\SmartGlass' 'UserAuthPolicy' 'dword' 0 'System | SmartGlass\UserAuthPolicy'
Add 'DEFAULTUSER' 'Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications' 'GlobalUserDisabled' 'dword' 1 'AppAccess | BackgroundAccessApplications\GlobalUserDisabled'
Add 'DEFAULTUSER' 'Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32' '' 'string' '' 'ContextMenu | InprocServer32\'
Add 'DEFAULTUSER' 'Software\Microsoft\Windows\CurrentVersion\Search' 'BackgroundAppGlobalToggle' 'dword' 0 'AppAccess | Search\BackgroundAppGlobalToggle'
Add 'DEFAULTUSER' 'Software\Classes\Local Settings\Software\Microsoft\Windows\Shell' 'BagMRU Size' 'dword' 1 'Privacy | Shell\BagMRU Size'
Add 'DEFAULTUSER' 'Control Panel\International\User Profile' 'HttpAcceptLanguageOptOut' 'dword' 1 'Privacy | User Profile\HttpAcceptLanguageOptOut'
$json = ConvertTo-Json -InputObject ($out | ForEach-Object { [pscustomobject]$_ }) -Depth 4
[IO.File]::WriteAllText('C:\Users\hos\Documents\GitHub\KOS\data\image\registry.json', $json, (New-Object Text.UTF8Encoding $false))
"entries: $($out.Count)"
$out | Group-Object { $_.hive } | ForEach-Object { "$($_.Name): $($_.Count)" }
