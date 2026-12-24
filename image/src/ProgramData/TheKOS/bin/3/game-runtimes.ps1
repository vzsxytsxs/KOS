# Microsoft's Visual C++ runtimes (2005 to 2015-2022, x86 and x64) and the DirectX June 2010 runtime. They are not in the image (their licenses):
# they are downloaded from Microsoft here, at first boot, by RunOnce (84-first-boot) and, if that failed (no network yet), at a later sign-in
# (first-boot.ps1, then this script with -AtSignIn until everything is there). Links, sizes and SHA-256 are the entries of
# manifests\downloads.json (a test keeps them equal). Nothing runs unless the file matches and Microsoft Corporation signed it; DirectX is
# unpacked first and its DXSETUP.exe must be signed by Microsoft too.
# Usage (administrator): game-runtimes.ps1 -Install    exit 0 = all are there, 1 = something is missing
#                        game-runtimes.ps1             the same answer, only reads
#                        game-runtimes.ps1 -AtSignIn   not elevated: asks, then installs what is missing (one administrator prompt, none with UAC off);
#                                                       removes its Run entry when done or when the user says No
param([switch]$Install, [switch]$AtSignIn)
$env:PSModulePath = "$PSHOME\Modules" # elevated through RunAs or a task (no KOS environment): modules only from Windows' folders, never the user's

$Packages = @(
    @{ Id = 'vc2005-x64'; Name = '^Microsoft Visual C\+\+ 2005 Redistributable \(x64\)'; Arguments = @('/q'); Url = 'https://download.microsoft.com/download/8/B/4/8B42259F-5D70-43F4-AC2E-4B208FD8D66A/vcredist_x64.EXE'; Sha256 = '4487570BD86E2E1AAC29DB2A1D0A91EB63361FCAAC570808EB327CD4E0E2240D'; Size = 3179000 }
    @{ Id = 'vc2005-x86'; Name = '^Microsoft Visual C\+\+ 2005 Redistributable$'; Arguments = @('/q'); Url = 'https://download.microsoft.com/download/8/B/4/8B42259F-5D70-43F4-AC2E-4B208FD8D66A/vcredist_x86.EXE'; Sha256 = '8648C5FC29C44B9112FE52F9A33F80E7FC42D10F3B5B42B2121542A13E44ADFD'; Size = 2710520 }
    @{ Id = 'vc2008-x64'; Name = '^Microsoft Visual C\+\+ 2008 Redistributable - x64'; Arguments = @('/q'); Url = 'https://download.microsoft.com/download/5/D/8/5D8C65CB-C849-4025-8E95-C3966CAFD8AE/vcredist_x64.exe'; Sha256 = 'C5E273A4A16AB4D5471E91C7477719A2F45DDADB76C7F98A38FA5074A6838654'; Size = 5211080 }
    @{ Id = 'vc2008-x86'; Name = '^Microsoft Visual C\+\+ 2008 Redistributable - x86'; Arguments = @('/q'); Url = 'https://download.microsoft.com/download/5/D/8/5D8C65CB-C849-4025-8E95-C3966CAFD8AE/vcredist_x86.exe'; Sha256 = '8742BCBF24EF328A72D2A27B693CC7071E38D3BB4B9B44DEC42AA3D2C8D61D92'; Size = 4483040 }
    @{ Id = 'vc2010-x64'; Name = '^Microsoft Visual C\+\+ 2010 +x64 Redistributable'; Arguments = @('/q', '/norestart'); Url = 'https://download.microsoft.com/download/1/6/5/165255E7-1014-4D0A-B094-B6A430A6BFFC/vcredist_x64.exe'; Sha256 = 'F3B7A76D84D23F91957AA18456A14B4E90609E4CE8194C5653384ED38DADA6F3'; Size = 10277328 }
    @{ Id = 'vc2010-x86'; Name = '^Microsoft Visual C\+\+ 2010 +x86 Redistributable'; Arguments = @('/q', '/norestart'); Url = 'https://download.microsoft.com/download/1/6/5/165255E7-1014-4D0A-B094-B6A430A6BFFC/vcredist_x86.exe'; Sha256 = '99DCE3C841CC6028560830F7866C9CE2928C98CF3256892EF8E6CF755147B0D8'; Size = 8993744 }
    @{ Id = 'vc2012-x64'; Name = '^Microsoft Visual C\+\+ 2012 Redistributable \(x64\)'; Arguments = @('/install', '/quiet', '/norestart'); Url = 'https://download.microsoft.com/download/1/6/B/16B06F60-3B20-4FF2-B699-5E9B7962F9AE/VSU_4/vcredist_x64.exe'; Sha256 = '681BE3E5BA9FD3DA02C09D7E565ADFA078640ED66A0D58583EFAD2C1E3CC4064'; Size = 7186992 }
    @{ Id = 'vc2012-x86'; Name = '^Microsoft Visual C\+\+ 2012 Redistributable \(x86\)'; Arguments = @('/install', '/quiet', '/norestart'); Url = 'https://download.microsoft.com/download/1/6/B/16B06F60-3B20-4FF2-B699-5E9B7962F9AE/VSU_4/vcredist_x86.exe'; Sha256 = 'B924AD8062EAF4E70437C8BE50FA612162795FF0839479546CE907FFA8D6E386'; Size = 6554576 }
    @{ Id = 'vc2013-x64'; Name = '^Microsoft Visual C\+\+ 2013 Redistributable \(x64\)'; Arguments = @('/install', '/quiet', '/norestart'); Url = 'https://download.visualstudio.microsoft.com/download/pr/10912041/cee5d6bca2ddbcd039da727bf4acb48a/vcredist_x64.exe'; Sha256 = 'A4BBA7701E355AE29C403431F871A537897C363E215CAFE706615E270984F17C'; Size = 7200744 }
    @{ Id = 'vc2013-x86'; Name = '^Microsoft Visual C\+\+ 2013 Redistributable \(x86\)'; Arguments = @('/install', '/quiet', '/norestart'); Url = 'https://download.visualstudio.microsoft.com/download/pr/10912113/5da66ddebb0ad32ebd4b922fd82e8e25/vcredist_x86.exe'; Sha256 = '53B605D1100AB0A88B867447BBF9274B5938125024BA01F5105A9E178A3DCDBD'; Size = 6510136 }
    @{ Id = 'vc14-x64'; Name = '^Microsoft Visual C\+\+ (2015-20\d\d|v14) (x64 Redistributable|Redistributable \(x64\))'; Arguments = @('/install', '/quiet', '/norestart'); Url = 'https://download.visualstudio.microsoft.com/download/pr/e9604e21-4b79-4096-a4b3-1b63d4b55b4d/CC0FF0EB1DC3F5188AE6300FAEF32BF5BEEBA4BDD6E8E445A9184072096B713B/VC_redist.x64.exe'; Sha256 = 'CC0FF0EB1DC3F5188AE6300FAEF32BF5BEEBA4BDD6E8E445A9184072096B713B'; Size = 25635768 }
    @{ Id = 'vc14-x86'; Name = '^Microsoft Visual C\+\+ (2015-20\d\d|v14) (x86 Redistributable|Redistributable \(x86\))'; Arguments = @('/install', '/quiet', '/norestart'); Url = 'https://download.visualstudio.microsoft.com/download/pr/e9604e21-4b79-4096-a4b3-1b63d4b55b4d/0C09F2611660441084CE0DF425C51C11E147E6447963C3690F97E0B25C55ED64/VC_redist.x86.exe'; Sha256 = '0C09F2611660441084CE0DF425C51C11E147E6447963C3690F97E0B25C55ED64'; Size = 13953392 }
    @{ Id = 'directx-jun2010'; Name = ''; Arguments = @('/silent'); Url = 'https://download.microsoft.com/download/8/4/A/84A35BF1-DAFE-4AE8-82AF-AD2AE20B6B14/directx_Jun2010_redist.exe'; Sha256 = '053F76DCBB28802E23341B6A787E3B0791C0FA5C8D4D011B1044172DBF89C73B'; Size = 100275120 }
)
$Signer = 'Microsoft Corporation'
$programData = [Environment]::GetFolderPath('CommonApplicationData')

function Get-Installed {
    @(foreach ($view in 'Registry64', 'Registry32') {
        $root = [Microsoft.Win32.RegistryKey]::OpenBaseKey('LocalMachine', $view).OpenSubKey('SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall')
        foreach ($name in $root.GetSubKeyNames()) { $root.OpenSubKey($name).GetValue('DisplayName') }
    })
}

function Get-Missing {
    $names = Get-Installed
    @($Packages | Where-Object {
        if ($_.Id -eq 'directx-jun2010') { -not (Test-Path -LiteralPath (Join-Path ([Environment]::SystemDirectory) 'd3dx9_43.dll')) }
        else { $pattern = $_.Name; -not ($names -match $pattern) }
    })
}

function Test-Signer($path) {
    $signature = Get-AuthenticodeSignature -LiteralPath $path
    $name = if ($signature.SignerCertificate) { $signature.SignerCertificate.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName, $false) }
    if ($signature.Status -ne 'Valid' -or $name -cne $Signer) { throw "$(Split-Path -Leaf $path) isn't signed by $Signer ($($signature.Status), $name)." }
}

$missing = Get-Missing
if ($AtSignIn) {
    $runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    if ($missing) {
        Add-Type -AssemblyName System.Windows.Forms
        $answer = [Windows.Forms.MessageBox]::Show(
            "Some of Microsoft's Visual C++ and DirectX runtimes, which many games need, couldn't be installed during setup (probably no internet connection then).`n`nDownload and install them now from Microsoft? Windows will ask for administrator rights.`n`nNo: KOS stops asking; you can install them later in KOS Toolbox > Install.",
            'KOS', 'YesNo', 'Information')
        if ($answer -ne 'Yes') { Remove-ItemProperty -Path $runKey -Name 'KOSGameRuntimes' -ErrorAction SilentlyContinue; exit 0 }
        $ps = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
        try { Start-Process $ps -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-Install' -Verb RunAs -WindowStyle Hidden -Wait }
        catch { exit 1 } # the administrator prompt was refused: again at the next sign-in
        $missing = Get-Missing
    }
    if ($missing) { exit 1 }
    Remove-ItemProperty -Path $runKey -Name 'KOSGameRuntimes' -ErrorAction SilentlyContinue
    exit 0
}
if (-not $missing) { Write-Output 'Visual C++ and DirectX runtimes: installed'; exit 0 }
if (-not $Install) { Write-Output "Missing: $(($missing | ForEach-Object Id) -join ', ')"; exit 1 }

# Installers run elevated from a NEW folder of their own, made directly in TheKOS (a real folder owned by SYSTEM or Administrators),
# born owned by Administrators with only SYSTEM and Administrators allowed to write (as dotnet-runtime.ps1).
$theKos = Join-Path $programData 'TheKOS'
$dir = Join-Path $theKos ('runtimes-' + [guid]::NewGuid().ToString('N'))
try {
    $parent = Get-Item -LiteralPath $theKos -Force -ErrorAction Stop
    if ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "$theKos is a link: refused." }
    $parentOwner = (Get-Acl -LiteralPath $theKos).GetOwner([Security.Principal.SecurityIdentifier]).Value
    if ($parentOwner -notin 'S-1-5-18', 'S-1-5-32-544') { throw "$theKos is owned by $parentOwner, not SYSTEM or Administrators: refused." }
    $acl = New-Object Security.AccessControl.DirectorySecurity
    $acl.SetOwner((New-Object Security.Principal.SecurityIdentifier 'S-1-5-32-544'))
    $acl.SetAccessRuleProtection($true, $false)
    foreach ($sid in 'S-1-5-18', 'S-1-5-32-544') {
        $acl.AddAccessRule((New-Object Security.AccessControl.FileSystemAccessRule -ArgumentList (New-Object Security.Principal.SecurityIdentifier $sid), 'FullControl', 'ContainerInherit, ObjectInherit', 'None', 'Allow'))
    }
    [void][IO.Directory]::CreateDirectory($dir, $acl)
    # the installers unpack into TEMP: a folder inside this one, never the user's own (which their unelevated programs can write in)
    $env:TEMP = $env:TMP = [IO.Directory]::CreateDirectory((Join-Path $dir 'temp')).FullName
    $owner = (Get-Acl -LiteralPath $dir).GetOwner([Security.Principal.SecurityIdentifier]).Value
    if ($owner -ne 'S-1-5-32-544') { throw "$dir is owned by $owner, not Administrators: refused." }
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $ProgressPreference = 'SilentlyContinue'
    foreach ($p in $missing) {
        try {
            $file = Join-Path $dir "$($p.Id).exe"
            Invoke-WebRequest -Uri $p.Url -OutFile $file -UseBasicParsing -TimeoutSec 900
            $length = (Get-Item -LiteralPath $file).Length
            if ($length -ne $p.Size) { throw "The download has $length bytes, not $($p.Size)." }
            $stream = [IO.File]::OpenRead($file)
            try { $hash = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($stream)) -replace '-', '' } finally { $stream.Dispose() }
            if ($hash -ne $p.Sha256) { throw "The download's SHA-256 is $hash, not the pinned one." }
            Test-Signer $file
            if ($p.Id -eq 'directx-jun2010') {
                $unpack = Join-Path $dir 'dx'
                $x = Start-Process -FilePath $file -ArgumentList '/Q', "/T:$unpack" -Wait -PassThru
                $file = Join-Path $unpack 'DXSETUP.exe'
                if (-not (Test-Path -LiteralPath $file)) { throw "DXSETUP.exe wasn't unpacked (exit code $($x.ExitCode))." }
                Test-Signer $file
            }
            $run = Start-Process -FilePath $file -ArgumentList $p.Arguments -Wait -PassThru
            Write-Output "$($p.Id) installer exit code $($run.ExitCode)"
        } catch {
            Write-Output "$($p.Id) not installed: $($_.Exception.Message)"
        }
    }
} catch {
    Write-Output "Runtimes not installed: $($_.Exception.Message)"
} finally {
    # a new folder only SYSTEM and Administrators write in: nothing else put a link there
    try { if ([IO.Directory]::Exists($dir)) { [IO.Directory]::Delete($dir, $true) } } catch { Write-Output "Left $dir in place: $($_.Exception.Message)" }
}
$left = Get-Missing
if ($left) { Write-Output "Still missing: $(($left | ForEach-Object Id) -join ', ')"; exit 1 }
Write-Output 'Visual C++ and DirectX runtimes: installed'
exit 0
