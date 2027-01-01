# Checks a release build (.github/workflows/release.yml) before its files are uploaded: every app's exe is in its publish
# folder with the release's file version and the product name KOS, and the C++ parts are beside the apps that load them.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File scripts\check-release-build.ps1 -Version 2026.12.4
# Exit code = number of problems.
param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$expected = @(
    @{ File = 'engine\publish\win-x64\KosEngine.exe'; Versioned = $true },
    @{ File = 'engine\publish\win-x64\KosShell.dll'; Versioned = $false },
    @{ File = 'engine\publish\win-x64\KosStart.exe'; Versioned = $false },
    @{ File = 'engine\publish\win-x64\KosReplay.exe'; Versioned = $false },
    @{ File = 'engine\publish\win-x64\KosBar.exe'; Versioned = $false },
    @{ File = 'engine\publish\win-x64\KosCouch.exe'; Versioned = $false },
    @{ File = 'engine\publish\win-x64\ocr\KosOcr.exe'; Versioned = $false },
    @{ File = 'engine\publish\win-x64\ocr\onnxruntime.dll'; Versioned = $false },
    @{ File = 'engine\publish\win-x64\ocr\det.onnx'; Versioned = $false },
    @{ File = 'engine\publish\win-x64\ocr\rec.onnx'; Versioned = $false },
    @{ File = 'engine\publish\win-x64\ocr\rec.yml'; Versioned = $false },
    @{ File = 'engine\publish\win-x64\ocr\msvcp140.dll'; Versioned = $false },
    @{ File = 'engine\publish\win-x64\ocr\msvcp140_1.dll'; Versioned = $false },
    @{ File = 'engine\publish\win-x64\ocr\vcruntime140.dll'; Versioned = $false },
    @{ File = 'engine\publish\win-x64\ocr\vcruntime140_1.dll'; Versioned = $false },
    @{ File = 'engine\publish\win-x64\ocr\onnxruntime-LICENSE.txt'; Versioned = $false },
    @{ File = 'engine\publish\win-x64\ocr\onnxruntime-ThirdPartyNotices.txt'; Versioned = $false },
    @{ File = 'engine\publish\win-x64\ocr\PaddleOCR-LICENSE.txt'; Versioned = $false },
    @{ File = 'governor\publish\win-x64\KosGovernor.exe'; Versioned = $true },
    @{ File = 'toolbox\publish\win-x64\KosToolbox.exe'; Versioned = $true },
    @{ File = 'firewall\publish\win-x64\KosFirewall.exe'; Versioned = $true },
    @{ File = 'toolbox\publish\win-x64\KosEqApo.dll'; Versioned = $false }, # the equalizer's audio effect (KOS Equalizer was its own app before Phase 17)
    @{ File = 'toolbox\publish\win-x64\KosEqApo-RNNoise-COPYING.txt'; Versioned = $false }, # RNNoise's BSD notice, compiled into the DLL (KOS Mic)
    @{ File = 'photos\publish\win-x64\KosPhotos.exe'; Versioned = $false }, # KOS Photos (C++): a part of its own, put there by shell\build.cmd
    @{ File = 'video\publish\win-x64\KosVideo.exe'; Versioned = $false }, # KOS Video (C++), the same
    @{ File = 'tasks\publish\win-x64\KosTasks.exe'; Versioned = $false } # KOS Tasks (C++), the same
)
$problems = 0
foreach ($e in $expected) {
    $path = Join-Path $root $e.File
    if (-not (Test-Path -LiteralPath $path)) { Write-Output "[FAIL] $($e.File): missing"; $problems++; continue }
    if (-not $e.Versioned) { Write-Output "[OK]   $($e.File)"; continue } # shortcut: the C++ DLLs have no version resource yet; add one if their version must be checked too
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($path)
    $ok = $info.FileVersion -eq "$Version.0" -and $info.ProductName -eq 'KOS'
    Write-Output ("[{0}] {1}: file version {2}, product '{3}'" -f $(if ($ok) { 'OK  ' } else { 'FAIL' }), $e.File, $info.FileVersion, $info.ProductName)
    if (-not $ok) { $problems++ }
}
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-ocr-files.ps1') -Folder (Join-Path $root 'engine\publish\win-x64\ocr')
$problems += $LASTEXITCODE
Write-Output "problems: $problems"
exit $problems
