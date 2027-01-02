<#
Generates the C# of the tweak catalog from the data files: data\tweaks\<name>.json -> toolbox\src\KosToolbox.Core\Catalog\Generated\KosCatalog.<Category>.g.cs, and
Generated\KosCatalog.Generated.g.cs (the list of generated categories and the display order, from data\tweaks\order.json).
The JSON is the only place the entries are written; the generated files are committed (the build and CI check that they are up to date, they never write them).

Entry types: "service-choice" (a service's start type as a choice, Services page) and "tweak" (a toggle or a choice with registry, service, BCD... settings, scripts, flags and risk).
Texts: a string "@Txt.Name" is the Txt text of that name (a text that already lives in Text\Txt*.cs is not copied here).
Portuguese (Phase 16): every other text an entry shows has its Portuguese (Brazil) in the entry's "pt" object, under the same key ("name", "description", "friendly",
"securityNote", "confirmationNote", "risk" for risk.note, "evidence" for evidence.note, "options" { option key: label }); the generator refuses an entry with one missing,
one given for a "@Txt." text, or a key it doesn't know, and writes the pair as UiLanguage.Pick(English, Portuguese). Tabs, groups, sources and notes have no "pt"
(tabs and groups are keys: Txt.CatalogHeading shows them).

Usage: powershell -NoProfile -File data\Generate-Catalog.ps1            writes the generated files
       powershell -NoProfile -File data\Generate-Catalog.ps1 -Check     exit 1 when a generated file is out of date, missing or has no JSON

The files are LF and UTF-8 without BOM, with every non-ASCII character escaped, so the result does not depend on the checkout's line endings or on the code page.
#>
param([switch]$Check, [string]$DataDir, [string]$OutDir)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2

$repo = Split-Path $PSScriptRoot
if (-not $DataDir) { $DataDir = Join-Path $PSScriptRoot 'tweaks' }
if (-not $OutDir) { $OutDir = Join-Path $repo 'toolbox\src\KosToolbox.Core\Catalog\Generated' }

# C# string literal of $s: quotes and backslashes escaped, control and non-ASCII characters as \uXXXX.
function Get-Literal([string]$s) {
    $sb = New-Object Text.StringBuilder
    [void]$sb.Append('"')
    foreach ($c in $s.ToCharArray()) {
        switch ($c) {
            '"'  { [void]$sb.Append('\"') }
            '\'  { [void]$sb.Append('\\') }
            default { if ([int]$c -lt 32 -or [int]$c -gt 126) { [void]$sb.AppendFormat('\u{0:x4}', [int]$c) } else { [void]$sb.Append($c) } }
        }
    }
    [void]$sb.Append('"')
    $sb.ToString()
}

# The text of a comment: anything outside printable ASCII is written as \uXXXX, so no character that C# takes for a line end (U+2028, U+2029, U+0085, CR, LF...) can end the comment and start code.
function Get-CommentText($s, [string]$where) {
    if ($s -isnot [string]) { throw "$where : a note is a string." }
    $sb = New-Object Text.StringBuilder
    foreach ($c in $s.ToCharArray()) { if ([int]$c -lt 32 -or [int]$c -gt 126) { [void]$sb.AppendFormat('\u{0:x4}', [int]$c) } else { [void]$sb.Append($c) } }
    $sb.ToString()
}

function Has($o, [string]$name) { $o.PSObject.Properties.Name -contains $name }
function Opt($o, [string]$name) { if (Has $o $name) { $o.$name } else { $null } }
function Need-String($e, [string]$name, [string]$where) {
    if (-not (Has $e $name) -or $e.$name -isnot [string] -or $e.$name.Length -eq 0) { throw "$where : '$name' must be a non-empty string." }
}

# A text: "@Txt.Name" is a Txt constant, anything else a literal.
function Get-Text($v, [string]$where) {
    if ($v -isnot [string]) { throw "$where : a text must be a string." }
    if ($v -cmatch '^@Txt\.([A-Za-z][A-Za-z0-9]*)\z') { return 'Txt.' + $Matches[1] }
    Get-Literal $v
}
# A shown text with its Portuguese: "@Txt.Name" is the Txt text (which has its own), anything else UiLanguage.Pick(English, pt.<key>).
# A missing pt is recorded and reported at the end of the entry (Assert-PtComplete), so the entry's other checks keep their own messages.
function Get-Pair($v, $e, [string]$key, [string]$where) {
    if ($v -isnot [string]) { throw "$where : a text must be a string." }
    if ($v -cmatch '^@Txt\.([A-Za-z][A-Za-z0-9]*)\z') { $script:PtTxt += $key; return 'Txt.' + $Matches[1] }
    $script:PtUsed += $key
    $pt = Get-PtValue $e $key
    if ($pt -isnot [string] -or $pt.Length -eq 0) { $script:PtMissing += $key; return 'null' }
    'UiLanguage.Pick(' + (Get-Literal $v) + ', ' + (Get-Literal $pt) + ')'
}
# pt.<key>, or pt.options.<option> for "options.<option>"; $null when absent.
function Get-PtValue($e, [string]$key) {
    if (-not (Has $e 'pt') -or $null -eq $e.pt) { return $null }
    $o = $e.pt
    foreach ($part in $key.Split([char[]]@('.'), 2)) { if ($null -eq $o -or $o -isnot [pscustomobject] -or -not (Has $o $part)) { return $null }; $o = $o.$part }
    $o
}
function Reset-Pt { $script:PtUsed = @(); $script:PtMissing = @(); $script:PtTxt = @() }
# After an entry: every text has its Portuguese, and "pt" holds nothing else (a misspelt key, or the pt of a "@Txt." text).
function Assert-PtComplete($e, [string]$where) {
    if ((Has $e 'pt') -and $e.pt -isnot [pscustomobject]) { throw "$where : pt is an object of texts." }
    if ($script:PtMissing.Count -gt 0) { throw "$where : the Portuguese is missing for $($script:PtMissing -join ', ') (pt.<key>: every text the entry shows has its Portuguese)." }
    if (-not (Has $e 'pt')) { return }
    foreach ($p in $e.pt.PSObject.Properties) {
        if ($p.Name -ceq 'options') {
            if ($p.Value -isnot [pscustomobject]) { throw "$where : pt.options is an object { option key: label }." }
            $keys = @($p.Value.PSObject.Properties | ForEach-Object { "options.$($_.Name)" })
        }
        else { $keys = @($p.Name) }
        foreach ($k in $keys) {
            if ($script:PtTxt -ccontains $k) { throw "$where : pt.$k is not needed: that text is a Txt text, which has its own Portuguese." }
            if ($script:PtUsed -cnotcontains $k) { throw "$where : pt.$k is not a text of this entry." }
        }
    }
}

# The literal of an option key or a value (null is null).
function Get-Opt-Literal($v) { if ($null -eq $v) { 'null' } else { Get-Literal $v } }

# ---------------------------------------------------------------- service-choice

# The names of the constants that ServiceChoice (Catalog\KosCatalog.Services.cs) takes.
$StartConstant = @{ boot = 'BootStart'; system = 'SystemStart'; auto = 'Automatic'; manual = 'Manual'; disabled = 'Disabled' }

function Get-ServiceChoiceLine($e, $groups, $file) {
    $where = "$file, service $($e.service)"
    foreach ($k in 'service', 'friendly', 'description', 'group', 'kosDefault', 'windowsDefault', 'starts') {
        if ($e.PSObject.Properties.Name -notcontains $k) { throw "$where : missing '$k'." }
    }
    # Same rules as the schema (data\schema\tweaks.schema.json): the build must not depend on the tests to refuse a bad file. -cmatch: the case counts; \z: no trailing newline.
    if ($e.service -isnot [string] -or $e.service -cnotmatch '^[A-Za-z0-9_.-]+\z') { throw "$where : 'service' must be a name of letters, digits, _ . -" }
    foreach ($k in 'friendly', 'description', 'group') { if ($e.$k -isnot [string] -or $e.$k.Length -eq 0) { throw "$where : '$k' must be a non-empty string." } }
    $starts = @($e.starts)
    if ($starts.Count -lt 2) { throw "$where : 'starts' needs at least two options." }
    foreach ($s in $starts + $e.kosDefault + $e.windowsDefault) { if (-not $StartConstant.ContainsKey($s)) { throw "$where : '$s' is not a start type." } }
    if ($starts -notcontains $e.kosDefault) { throw "$where : kosDefault '$($e.kosDefault)' is not one of the options." }
    if ($starts -notcontains $e.windowsDefault) { throw "$where : windowsDefault '$($e.windowsDefault)' is not one of the options." }
    if ($groups.PSObject.Properties.Name -notcontains $e.group) { throw "$where : group '$($e.group)' is not in the file's groups." }
    Reset-Pt
    $callArgs = @((Get-Literal $e.service), (Get-Pair $e.friendly $e 'friendly' $where), (Get-Pair $e.description $e 'description' $where), (Get-Text $groups.($e.group) $where),
                  $StartConstant[$e.kosDefault], $StartConstant[$e.windowsDefault]) + @($starts | ForEach-Object { $StartConstant[$_] })
    Assert-PtComplete $e $where
    "        ServiceChoice($($callArgs -join ', ')),"
}

# ---------------------------------------------------------------- tweak

$SettingClasses = @('AntiCheatCompatSetting', 'BarPartSetting', 'BcdSetting', 'CfgSetting', 'CrossDeviceResumeExeSetting', 'DmaRemappingSetting', 'DxSetting', 'FirewallRuleSetting', 'FirewallRulesSetting', 'HibernationSetting',
    'HostsGdidSetting', 'KosFirewallSetting', 'KosStartAnimationsSetting', 'KosStartFramesSetting', 'KosStartLayoutSetting', 'KosStartPanelSetting', 'KosStartSetting', 'NagleSetting', 'OpenShellAutoStartSetting', 'OptionalFeatureSetting', 'PowerSetting', 'ProcessMitigationsSetting', 'RegistryKeySetting',
    'ReleasePinSetting', 'RenamedExeSetting', 'StartMenuHostSetting', 'TaskManagerSetting', 'UtilmanSetting', 'WriteCacheFlushSetting', 'XhciImodSetting')
# The settings that weaken a protection (UAC bypass at the login screen, CFG, process mitigations, the firewall, the RW driver): an entry that uses one must be High risk, so it asks for confirmation.
$RiskOnlyClasses = @('UtilmanSetting', 'CfgSetting', 'ProcessMitigationsSetting', 'KosFirewallSetting', 'XhciImodSetting')
# Registry keys and boot elements that hold a protection: any entry that writes them must be High risk too (the 'risk' block is what makes the toolbox ask before it applies the risky option).
$RiskRegistryPaths = @('\\Policies\\Microsoft\\WindowsFirewall', '\\DeviceGuard$', '\\DeviceGuard\\Scenarios\\(HypervisorEnforcedCodeIntegrity|CredentialGuard|SystemGuard)', '\\Control\\CI\\', 'Windows Defender', '\\FirewallPolicy')
$RiskBcdElements = @('nx', 'testsigning', 'nointegritychecks', 'loadoptions', 'debug', 'bootdebug', 'disableelamdrivers')
# Registry values whose NAME holds a protection wherever the key is (the Spectre/Meltdown mitigations live in Memory Management with other tweaks)
$RiskRegistryNames = @('FeatureSettings', 'FeatureSettingsOverride', 'FeatureSettingsOverrideMask')
# The methods an entry may name (KosCatalog.Delegates.cs, or a method of another class): a new one is added here on purpose.
$Delegates = @('IntelOnly', 'AmdOnly', 'StartMenus.SearchUnavailable', 'DefenderMode.Unavailable', 'XhciRefuse', 'XhciPrepare', 'StartMenuPrepare', 'DefenderRefuse', 'KosFirewallRefuse', 'VbsSecurityDetail', 'HvciSecurityDetail', 'ClipSettings.HotkeyWarning')
$Hives = @('LocalMachine', 'CurrentUser')
$ValueKinds = @('DWord', 'QWord', 'String', 'ExpandString', 'MultiString', 'Binary')

function Get-Target($t, [string]$where) {
    if ($null -eq $t) { return 'Del' }
    if ($t -is [string]) { return 'S(' + (Get-Literal $t) + ')' }
    if ($t -is [pscustomobject]) {
        $names = @($t.PSObject.Properties.Name)
        if ($names.Count -eq 1 -and $names[0] -ceq 'any' -and $t.any -eq $true) { return 'Any' }
        if ($names.Count -eq 1 -and $names[0] -ceq 'setOrAbsent' -and $t.setOrAbsent -is [string]) { return 'Target.SetOrAbsent(' + (Get-Literal $t.setOrAbsent) + ')' }
    }
    throw "$where : a target is a string (set), null (delete), {""any"":true} or {""setOrAbsent"":""v""}."
}

function Get-SettingArg($a, [string]$where) {
    if ($a -is [string]) { return Get-Literal $a }
    if ($a -is [bool]) { if ($a) { return 'true' } else { return 'false' } }
    if ($a -is [pscustomobject]) {
        $names = @($a.PSObject.Properties.Name)
        if ($names.Count -eq 1 -and $names[0] -ceq 'guid' -and $a.guid -is [string] -and $a.guid -cmatch '^[0-9a-fA-F]{8}-([0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}\z') { return 'new Guid(' + (Get-Literal $a.guid) + ')' }
        if ($names.Count -eq 1 -and $names[0] -ceq 'windowsFolder' -and $a.windowsFolder -is [string] -and $a.windowsFolder.Length -gt 0) {
            foreach ($seg in $a.windowsFolder.Split('\')) { if ($seg -cnotmatch '^[A-Za-z0-9 _.()+-]+\z' -or $seg -ceq '.' -or $seg -ceq '..') { throw "$where : a windowsFolder is a relative path with no empty, . or .. segment." } }
            return 'Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), ' + ((@($a.windowsFolder.Split('\')) | ForEach-Object { Get-Literal $_ }) -join ', ') + ')'
        }
    }
    throw "$where : a setting argument is a string, a boolean, {""guid"":""...""} or {""windowsFolder"":""sub\\path""}."
}

function Get-SettingExpression($s, [string]$where) {
    switch ($s.type) {
        'registry' {
            foreach ($k in 'hive', 'path', 'name', 'kind') { if (-not (Has $s $k) -or $s.$k -isnot [string]) { throw "$where : a registry setting needs '$k'." } }
            if ($s.path -cnotmatch '^[^\\]+(\\[^\\]+)*\z') { throw "$where : the registry path '$($s.path)' is key names joined by single backslashes (no empty segment, no leading or trailing backslash)." }
            if ($RiskRegistryNames -icontains $s.name -and -not $script:EntryRiskIsComplete) { throw "$where : the registry value '$($s.name)' holds a protection (the Spectre/Meltdown mitigations): the entry must be High risk." }
            foreach ($p in $RiskRegistryPaths) { if ($s.path -match $p -and -not $script:EntryRiskIsComplete) { throw "$where : the registry path '$($s.path)' holds a protection (memory integrity, driver blocklist, Defender, firewall policy): the entry must be High risk." } }
            if ($Hives -cnotcontains $s.hive) { throw "$where : unknown hive '$($s.hive)'." }
            if ($ValueKinds -cnotcontains $s.kind) { throw "$where : unknown value kind '$($s.kind)'." }
            $init = @()
            if (Has $s 'requiredKey') { $init += 'RequiredKey = ' + (Get-Literal $s.requiredKey) }
            if (Has $s 'requiredKeyMessage') { $init += 'RequiredKeyMessage = ' + (Get-Literal $s.requiredKeyMessage) }
            $e = "new RegistrySetting(Hive.$($s.hive), $(Get-Literal $s.path), $(Get-Literal $s.name), RegistryValueKind.$($s.kind))"
            if ($init) { $e += ' { ' + ($init -join ', ') + ' }' }
            return $e
        }
        'service-start' {
            if (-not (Has $s 'service') -or $s.service -isnot [string] -or $s.service -cnotmatch '^[A-Za-z0-9_.-]+\z') { throw "$where : 'service' must be a name of letters, digits, _ . -" }
            return 'RegistrySetting.ServiceStart(' + (Get-Literal $s.service) + ')'
        }
        'custom' {
            if (-not (Has $s 'class') -or $SettingClasses -cnotcontains $s.class) { throw "$where : unknown setting class '$(Opt $s 'class')'." }
            if ($RiskOnlyClasses -ccontains $s.class -and -not $script:EntryRiskIsComplete) { throw "$where : $($s.class) weakens a protection: the entry must be High risk (a 'risk' block with a note, and a lessSecureOption or risk.alsoOptions)." }
            if ($s.class -ceq 'BcdSetting' -and (@($s.args).Count -ne 1 -or @($s.args)[0] -isnot [string] -or @($s.args)[0] -cnotmatch '^[a-z0-9]+\z')) { throw "$where : a boot element is one lower-case word (it goes into a bcdedit command line)." }
            if ($s.class -ceq 'BcdSetting' -and $RiskBcdElements -icontains (@($s.args)[0]) -and -not $script:EntryRiskIsComplete) { throw "$where : the boot setting '$(@($s.args)[0])' weakens a protection: the entry must be High risk." }
            $a = @(); if (Has $s 'args') { $a = @($s.args) }
            return 'new ' + $s.class + '(' + ((@($a | ForEach-Object { Get-SettingArg $_ $where })) -join ', ') + ')'
        }
        default { throw "$where : unknown setting type '$($s.type)'." }
    }
}

function Get-DelegateName($v, [string]$where) {
    if ($v -isnot [string] -or $Delegates -cnotcontains $v) { throw "$where : '$v' is not one of the methods an entry may name ($($Delegates -join ', '))." }
    $v
}

function Get-TweakText($e, [string]$file) {
    $where = "$file, tweak $(Opt $e 'id')"
    Need-String $e 'id' $where
    if ($e.id -cnotmatch '^[A-Za-z0-9][A-Za-z0-9._-]*\z') { throw "$where : bad id." }
    foreach ($k in 'name', 'description', 'page') { Need-String $e $k $where }
    if ($e.kind -cne 'toggle' -and $e.kind -cne 'choice') { throw "$where : kind is toggle or choice." }
    Reset-Pt
    $tab = 'null'; if (Has $e 'tab') { $tab = Get-Text $e.tab $where }
    $group = 'null'; if (Has $e 'group') { $group = Get-Text $e.group $where }

    # the options a target, a script or a default may name
    $optionKeys = @('off', 'on')
    $head = $null
    if ($e.kind -ceq 'toggle') {
        if (Has $e 'options') { throw "$where : a toggle has the two standard options; options are for a choice." }
        $head = "Toggle($(Get-Literal $e.id), $(Get-Pair $e.name $e 'name' $where), $(Get-Pair $e.description $e 'description' $where), $(Get-Literal $e.page), $tab, $group)"
    }
    else {
        if (-not (Has $e 'options') -or @($e.options).Count -lt 2) { throw "$where : a choice needs at least two options." }
        $optionKeys = @($e.options | ForEach-Object { $_.key })
        if (@($optionKeys | Select-Object -Unique).Count -ne $optionKeys.Count) { throw "$where : option keys must be different." }
        $labels = @($e.options | ForEach-Object { '(' + (Get-Literal $_.key) + ', ' + (Get-Pair $_.label $e "options.$($_.key)" $where) + ')' })
        $head = "Choice($(Get-Literal $e.id), $(Get-Pair $e.name $e 'name' $where), $(Get-Pair $e.description $e 'description' $where), $(Get-Literal $e.page), $tab, $group, $($labels -join ', '))"
    }
    function Check-Option($o, $what) { if ($null -ne $o -and $optionKeys -cnotcontains $o) { throw "$where : $what '$o' is not one of the options ($($optionKeys -join ', '))." } }

    $script:EntryIsHighRisk = Has $e 'risk'
    $script:EntryRiskIsComplete = (Has $e 'risk') -and (Has $e.risk 'note') -and $e.risk.note -is [string] -and $e.risk.note.Length -gt 0 -and ((Has $e 'lessSecureOption') -or ((Has $e.risk 'alsoOptions') -and @($e.risk.alsoOptions).Count -gt 0))
    $lines = New-Object System.Collections.Generic.List[string]
    if (Has $e 'notes') { foreach ($n in @($e.notes)) { $lines.Add('        // ' + (Get-CommentText $n $where)) } }
    $lines.Add('        ' + $head)
    foreach ($s in @($e.settings)) {
        $expr = Get-SettingExpression $s $where
        $targets = @()
        foreach ($p in $s.targets.PSObject.Properties) {
            Check-Option $p.Name "a target of ${expr}: the option"
            $targets += '(' + (Get-Literal $p.Name) + ', ' + (Get-Target $p.Value $where) + ')'
        }
        if (-not $targets) { throw "$where : a setting has no targets." }
        if ((Has $s 'optional') -and $s.optional -eq $true) { $lines.Add("            .AddSpec($expr, true, $($targets -join ', '))") }
        else { $lines.Add("            .Add($expr, $($targets -join ', '))") }
    }
    if (Has $e 'scripts') {
        foreach ($p in $e.scripts.PSObject.Properties) {
            Check-Option $p.Name 'the script of option'
            $sc = $p.Value
            if (-not (Has $sc 'path') -or $sc.path -isnot [string] -or -not (Has $sc 'sha256') -or $sc.sha256 -cnotmatch '^[0-9A-F]{64}\z') { throw "$where : a script needs a path and an upper-case SHA-256." }
            # relative to ProgramData\TheKOS: no drive, no rooted path, no . or .. segment (ScriptRef joins it to the root)
            foreach ($seg in $sc.path.Split('\')) { if ($seg -cnotmatch '^[A-Za-z0-9 _.()&+-]+\z' -or $seg -ceq '.' -or $seg -ceq '..') { throw "$where : the script path '$($sc.path)' must be a relative path with no empty, . or .. segment." } }
            if ((Has $sc 'timeoutSeconds') -and ($sc.timeoutSeconds -isnot [int] -or $sc.timeoutSeconds -le 0)) { throw "$where : timeoutSeconds is a whole number above zero." }
            $init = @()
            # Args are appended to the command line cmd /c runs and Stdin is typed into the script: letters, digits, space, _ . - only (a & | > or quote would start another command).
            if (Has $sc 'args') { if ($sc.args -isnot [string] -or $sc.args -cnotmatch '^[A-Za-z0-9 _.-]*\z') { throw "$where : a script's args are letters, digits, space, _ . - only." }; $init += 'Args = ' + (Get-Literal $sc.args) }
            if (Has $sc 'stdin') { if ($sc.stdin -isnot [string] -or $sc.stdin -cnotmatch '^[A-Za-z0-9]*\r?\n\z') { throw "$where : a script's stdin is letters and digits and one line end." }; $init += 'Stdin = ' + (Get-Literal $sc.stdin) }
            if ((Has $sc 'requiresAdmin') -and $sc.requiresAdmin -eq $false) {
                if (@($e.settings | Where-Object { $_.type -ceq 'service-start' -or ($_.type -ceq 'registry' -and $_.hive -ceq 'LocalMachine') }).Count -gt 0) { throw "$where : a script with requiresAdmin false skips the owner check: not for an entry that writes machine-wide settings." }
                $init += 'RequiresAdmin = false'
            }
            if (Has $sc 'timeoutSeconds') { $init += 'Timeout = TimeSpan.FromSeconds(' + [int]$sc.timeoutSeconds + ')' }
            $obj = "new ScriptRef($(Get-Literal $sc.path), $(Get-Literal $sc.sha256))"
            if ($init) { $obj += ' { ' + ($init -join ', ') + ' }' }
            $lines.Add("            .Script($(Get-Literal $p.Name), $obj)")
        }
    }
    $with = @()
    if ((Has $e 'requiresReboot') -and $e.requiresReboot -eq $true) { $with += 't.RequiresReboot = true;' }
    if ((Has $e 'restartExplorer') -and $e.restartExplorer -eq $true) { $with += 't.RestartExplorer = true;' }
    if ((Has $e 'restorable') -and $e.restorable -eq $false) { $with += 't.Restorable = false;' }
    if (Has $e 'securityNote') { $with += 't.SecurityNote = ' + (Get-Pair $e.securityNote $e 'securityNote' $where) + ';' }
    if ((Has $e 'lessSecureOption') -and ($e.lessSecureOption -isnot [string] -or $e.lessSecureOption.Length -eq 0)) { throw "$where : lessSecureOption names an option." }
    if (Has $e 'lessSecureOption') { Check-Option $e.lessSecureOption 'lessSecureOption'; $with += 't.LessSecureOption = ' + (Get-Literal $e.lessSecureOption) + ';' }
    if (Has $e 'confirmationOption') { Check-Option $e.confirmationOption 'confirmationOption'; $with += 't.ConfirmationOption = ' + (Get-Literal $e.confirmationOption) + ';' }
    if (Has $e 'confirmationNote') { $with += 't.ConfirmationNote = ' + (Get-Pair $e.confirmationNote $e 'confirmationNote' $where) + ';' }
    if (Has $e 'kosDefault') { Check-Option $e.kosDefault 'kosDefault'; $with += 't.KosDefault = ' + (Get-Literal $e.kosDefault) + ';' }
    if (Has $e 'profileDefaults') {
        $pd = $e.profileDefaults
        Check-Option (Opt $pd 'basic') 'profileDefaults.basic'; Check-Option (Opt $pd 'advanced') 'profileDefaults.advanced'
        $with += 't.ProfileDefaults = (Basic: ' + (Get-Opt-Literal (Opt $pd 'basic')) + ', Advanced: ' + (Get-Opt-Literal (Opt $pd 'advanced')) + ');'
    }
    if (Has $e 'windowsDefault') { Check-Option $e.windowsDefault 'windowsDefault'; $with += 't.WindowsDefault = ' + (Get-Literal $e.windowsDefault) + ';' }
    if (Has $e 'source') { $with += 't.Source = ' + (Get-Text $e.source $where) + ';' }
    if (Has $e 'evidence') {
        $levels = @{ placebo = 'Placebo'; marginal = 'Marginal'; proven = 'Proven' }
        if (-not (Has $e.evidence 'level') -or $e.evidence.level -isnot [string] -or -not $levels.ContainsKey($e.evidence.level)) { throw "$where : evidence.level is placebo, marginal or proven." }
        if (-not (Has $e.evidence 'note')) { throw "$where : evidence needs a note (what was measured, on what)." }
        $with += "t.Evidence = Evidence.$($levels[$e.evidence.level]); t.EvidenceNote = " + (Get-Pair $e.evidence.note $e 'evidence' $where) + ';'
    }
    if (Has $e 'measurable') {
        if ($e.measurable -isnot [bool]) { throw "$where : measurable is true or false." }
        if ($e.measurable) { $with += 't.Measurable = true;' }
    }
    foreach ($d in @(@('compatibility', 'Compatibility'), @('refuse', 'Refuse'), @('prepare', 'Prepare'), @('securityDetail', 'SecurityDetail'), @('warning', 'Warning'))) {
        if (Has $e $d[0]) { $with += "t.$($d[1]) = $(Get-DelegateName $e.($d[0]) $where);" }
    }
    if ($with) { $lines.Add('            .With(t => { ' + ($with -join ' ') + ' })') }
    if (Has $e 'risk') {
        if (-not (Has $e.risk 'note')) { throw "$where : risk needs a note." }
        $also = @(); if (Has $e.risk 'alsoOptions') { foreach ($o in @($e.risk.alsoOptions)) { if ($o -isnot [string] -or $o.Length -eq 0) { throw "$where : risk.alsoOptions names options." }; Check-Option $o 'a risk option'; $also += ', ' + (Get-Literal $o) } }
        $lines.Add("            .HighRisk($(Get-Pair $e.risk.note $e 'risk' $where)$($also -join '')),")
    }
    else { $lines[$lines.Count - 1] += ',' }
    Assert-PtComplete $e $where
    ($lines -join "`n")
}

# ---------------------------------------------------------------- files

$Usings = "using KosToolbox.Core.Execution;`nusing KosToolbox.Core.Settings;`nusing KosToolbox.Core.Text;`nusing KosToolbox.Core.Tweaks;`nusing Microsoft.Win32;`nusing static KosToolbox.Core.Tweaks.Tweak;"

function ConvertTo-GeneratedSource([string]$jsonPath) {
    $name = Split-Path $jsonPath -Leaf
    $data = Get-Content -LiteralPath $jsonPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($data.category -ceq 'Generated') { throw "$name : 'Generated' is the name of the aggregate file." }
    if ($data.category -isnot [string] -or $data.category -cnotmatch '^[A-Z][A-Za-z0-9]*\z') { throw "$name : bad category (one name that starts with a capital letter, letters and digits only)." }
    $seen = @{}
    $ids = New-Object System.Collections.Generic.List[string]
    $kinds = @{}
    $lines = foreach ($e in @($data.entries)) {
        $kinds[[string]$e.type] = $true
        switch ($e.type) {
            'service-choice' {
                if ($seen.ContainsKey($e.service.ToLowerInvariant())) { throw "$name : service $($e.service) appears twice." }
                $seen[$e.service.ToLowerInvariant()] = $true
                Get-ServiceChoiceLine $e $data.groups $name
            }
            'tweak' {
                if ($seen.ContainsKey(([string]$e.id).ToLowerInvariant())) { throw "$name : tweak $($e.id) appears twice." }
                $seen[([string]$e.id).ToLowerInvariant()] = $true
                $ids.Add($e.id)
                Get-TweakText $e $name
            }
            default { throw "$name : unknown entry type '$($e.type)'." }
        }
    }
    if ($kinds.Count -gt 1) { throw "$name : a category file holds one entry type." }
    $sb = New-Object Text.StringBuilder
    [void]$sb.Append("// <auto-generated>`n// Generated by data\Generate-Catalog.ps1 from data\tweaks\$name. Do not edit this file: change the JSON and run the generator again.`n// </auto-generated>`n")
    [void]$sb.Append("$Usings`n`nnamespace KosToolbox.Core.Catalog;`n`n")
    [void]$sb.Append("public static partial class KosCatalog`n{`n    internal static IEnumerable<Tweak> $($data.category)Tweaks() => new[]`n    {`n")
    foreach ($l in $lines) { [void]$sb.Append($l).Append("`n") }
    [void]$sb.Append("    };`n}`n")
    [pscustomobject]@{ Category = $data.category; Text = $sb.ToString(); Ids = $ids; Main = ($kinds.ContainsKey('tweak')) }
}

try {
    $expected = @{}
    $mainCategories = New-Object System.Collections.Generic.List[string]
    $mainIds = @{}
    foreach ($f in Get-ChildItem -LiteralPath $DataDir -Filter *.json | Where-Object { $_.Name -ne 'order.json' } | Sort-Object Name) {
        $g = ConvertTo-GeneratedSource $f.FullName
        if ($expected.ContainsKey("KosCatalog.$($g.Category).g.cs")) { throw "$($f.Name) : the category $($g.Category) is already defined by another file." }
        $expected["KosCatalog.$($g.Category).g.cs"] = $g.Text
        if ($g.Main) {
            $mainCategories.Add($g.Category)
            foreach ($id in $g.Ids) { if ($mainIds.ContainsKey($id.ToLowerInvariant())) { throw "$($f.Name) : tweak $id is in two files." }; $mainIds[$id.ToLowerInvariant()] = $f.Name }
        }
    }
    # the display order of the main list
    $order = @()
    $orderPath = Join-Path $DataDir 'order.json'
    if (Test-Path -LiteralPath $orderPath) { $order = @((Get-Content -LiteralPath $orderPath -Raw -Encoding UTF8 | ConvertFrom-Json).order) }
    $inOrder = @{}
    foreach ($id in $order) { if ($id -isnot [string] -or $id -cnotmatch '^[A-Za-z0-9][A-Za-z0-9._-]*\z') { throw "order.json : bad id." }; if ($inOrder.ContainsKey($id.ToLowerInvariant())) { throw "order.json : $id appears twice." }; $inOrder[$id.ToLowerInvariant()] = $true }
    foreach ($id in $mainIds.Keys) { if (-not $inOrder.ContainsKey($id)) { throw "order.json : the generated tweak $id is not in the order." } }

    $agg = New-Object Text.StringBuilder
    [void]$agg.Append("// <auto-generated>`n// Generated by data\Generate-Catalog.ps1 from data\tweaks\*.json and data\tweaks\order.json. Do not edit this file: change the JSON and run the generator again.`n// </auto-generated>`n")
    [void]$agg.Append("using KosToolbox.Core.Tweaks;`n`nnamespace KosToolbox.Core.Catalog;`n`npublic static partial class KosCatalog`n{`n")
    [void]$agg.Append("    /// <summary>The tweaks of the generated categories that belong to the main list, in no particular order (the order is <see cref=`"CatalogOrder`"/>).</summary>`n")
    if ($mainCategories.Count -eq 0) { [void]$agg.Append("    internal static IEnumerable<Tweak> GeneratedMainTweaks() => Array.Empty<Tweak>();`n`n") }
    else { [void]$agg.Append("    internal static IEnumerable<Tweak> GeneratedMainTweaks() => " + (($mainCategories | ForEach-Object { "$($_)Tweaks()" }) -join ".Concat(") + (')' * ($mainCategories.Count - 1)) + ";`n`n") }
    [void]$agg.Append("    /// <summary>The ids of the main list in the order the catalog shows them (data\tweaks\order.json).</summary>`n    internal static string[] CatalogOrder() => new[]`n    {`n")
    foreach ($id in $order) { [void]$agg.Append("        $(Get-Literal $id),`n") }
    [void]$agg.Append("    };`n}`n")
    $expected['KosCatalog.Generated.g.cs'] = $agg.ToString()

    $problems = @()
    if (Test-Path -LiteralPath $OutDir) {
        foreach ($g in Get-ChildItem -LiteralPath $OutDir -Filter *.g.cs) { if (-not $expected.ContainsKey($g.Name)) { $problems += "$($g.Name) has no JSON in data\tweaks" } }
    }
    foreach ($name in $expected.Keys | Sort-Object) {
        $path = Join-Path $OutDir $name
        if ($Check) {
            if (-not (Test-Path -LiteralPath $path)) { $problems += "$name is missing"; continue }
            $now = [IO.File]::ReadAllText($path).Replace("`r`n", "`n")
            if ($now -ne $expected[$name]) { $problems += "$name is out of date" }
        }
        else {
            New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
            [IO.File]::WriteAllText($path, $expected[$name], (New-Object Text.UTF8Encoding($false)))
            Write-Host "wrote $name"
        }
    }
    if ($Check) {
        if ($problems) { $problems | ForEach-Object { Write-Host "[FAIL] $_" }; Write-Host 'Run: powershell -NoProfile -File data\Generate-Catalog.ps1'; exit 1 }
        Write-Host "The generated catalog files are up to date ($($expected.Count))."
    }
}
catch { Write-Host "[FAIL] $($_.Exception.Message)"; exit 1 }
