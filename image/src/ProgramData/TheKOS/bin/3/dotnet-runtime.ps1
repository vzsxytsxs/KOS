# Microsoft's .NET 8 Desktop Runtime, which KOS Toolbox, KOS Governor, KOS Firewall and KOS Equalizer need (KOS Engine doesn't). It isn't in the
# image (its license lets it be distributed only inside an application): it is downloaded from Microsoft here, at first boot, by RunOnce
# (84-first-boot) and, if that failed (no network yet), by first-boot.ps1 at a later sign-in once the user agrees.
# The link, size, SHA-256 and signer are the "dotnet-8" entry of manifests\downloads.json (a test keeps them equal). Nothing runs unless the file
# matches; the runtime is read back after the installer ends.
# Usage (administrator): dotnet-runtime.ps1 -Install    exit 0 = the runtime is there, 1 = it isn't
#                        dotnet-runtime.ps1             exit 0 = there, 1 = missing (only reads)
param([switch]$Install)
$env:PSModulePath = "$PSHOME\Modules" # elevated through RunAs, a verb or a task (no KOS environment): modules only from Windows' folders, never the user's

$Url = 'https://builds.dotnet.microsoft.com/dotnet/WindowsDesktop/8.0.34/windowsdesktop-runtime-8.0.34-win-x64.exe'
$Sha256 = '37AA8A02ACC1973DDD7E3DE993A02007CCEF26B48FA35B09D087FA8AB4602795'
$Size = 58431296
$Signer = '.NET' # the Authenticode signer's name, compared exactly (the manifest entry's publisher)

# Folders from the system, not from environment variables a user can set: this runs elevated.
$programFiles = [Environment]::GetFolderPath('ProgramFiles')
$programData = [Environment]::GetFolderPath('CommonApplicationData')

function Test-Runtime { [bool](Get-ChildItem -LiteralPath (Join-Path $programFiles 'dotnet\shared\Microsoft.WindowsDesktop.App') -Directory -Filter '8.0.*' -ErrorAction SilentlyContinue) }

if (Test-Runtime) { Write-Output '.NET 8 Desktop Runtime: installed'; exit 0 }
if (-not $Install) { Write-Output '.NET 8 Desktop Runtime: missing'; exit 1 }

# The installer runs elevated from a NEW folder of its own, made directly in TheKOS (which must be a real folder owned by SYSTEM or Administrators:
# whoever owns a folder can rename or swap what is in it), born owned by Administrators with only SYSTEM and Administrators allowed to write.
$theKos = Join-Path $programData 'TheKOS'
$dir = Join-Path $theKos ('dotnet-' + [guid]::NewGuid().ToString('N'))
$file = Join-Path $dir 'windowsdesktop-runtime-8.0.34-win-x64.exe'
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
    $owner = (Get-Acl -LiteralPath $dir).GetOwner([Security.Principal.SecurityIdentifier]).Value
    if ($owner -ne 'S-1-5-32-544') { throw "$dir is owned by $owner, not Administrators: refused." }
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest -Uri $Url -OutFile $file -UseBasicParsing -TimeoutSec 600
    $length = (Get-Item -LiteralPath $file).Length
    if ($length -ne $Size) { throw "The download has $length bytes, not $Size." }
    $stream = [IO.File]::OpenRead($file)
    try { $hash = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($stream)) -replace '-', '' } finally { $stream.Dispose() }
    if ($hash -ne $Sha256) { throw "The download's SHA-256 is $hash, not the pinned one." }
    $signature = Get-AuthenticodeSignature -LiteralPath $file
    $signerName = if ($signature.SignerCertificate) { $signature.SignerCertificate.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName, $false) }
    if ($signature.Status -ne 'Valid' -or $signerName -cne $Signer) { throw "The download isn't signed by $Signer ($($signature.Status), $signerName)." }
    $p = Start-Process -FilePath $file -ArgumentList '/install', '/quiet', '/norestart' -Wait -PassThru
    Write-Output ".NET 8 Desktop Runtime installer exit code $($p.ExitCode)"
} catch {
    Write-Output ".NET 8 Desktop Runtime not installed: $($_.Exception.Message)"
} finally {
    # The file, then the folder, never recursively (no link is followed); a folder something else wrote into stays and says so.
    try { if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) }; if ([IO.Directory]::Exists($dir)) { [IO.Directory]::Delete($dir, $false) } }
    catch { Write-Output "Left $dir in place: $($_.Exception.Message)" }
}
if (Test-Runtime) { Write-Output '.NET 8 Desktop Runtime: installed'; exit 0 }
Write-Output '.NET 8 Desktop Runtime: missing after the install'
exit 1
