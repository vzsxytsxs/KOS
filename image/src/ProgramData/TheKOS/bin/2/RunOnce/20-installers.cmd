:: KOS post-setup module 20-installers (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "20-installers"

:: installers (the Visual C++ and DirectX runtimes are offered by the first-boot assistant: their licenses don't clearly allow shipping them in an image)
echo [K?] 7z
if "!KOS_LOG_ENABLED!"=="1" (
    msiexec.exe /i "%programdata%\TheKOS\bin\1\7z2606-x64.msi" /passive /norestart /l*v "!KOS_LOG_DIR!\7zip.msi.log" >nul 2>&1
) else (
    msiexec.exe /i "%programdata%\TheKOS\bin\1\7z2606-x64.msi" /passive /norestart
)
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "7zip" "!KOS_RC!" "203" "7-Zip installer"
if not exist "%programfiles%\7-Zip\7z.exe" call "%KOS_LIB%" --lib :KOSLog "7zip-postcheck" "WARN" "1" "7z.exe not found after installer" "408"
cls

:: KOS Start is the Start menu (KOS Engine starts it at sign-in; KOS Toolbox: Windows > Visuals > Start menu). Windows' own Start menu is
:: renamed away, as the toolbox's KOS Start choice does (user decision, 2026-12-06: it never opens in KOS Start's place). Open-Shell is no
:: longer in the image: the toolbox installs it on demand.
Reg.exe add "HKCU\Software\TheKOS\Start" /v "Enabled" /t REG_DWORD /d "1" /f >nul 2>&1
set "KOS_SMEH=%windir%\SystemApps\Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy"
%SystemRoot%\superUser64.exe /ws taskkill.exe /im "StartMenuExperienceHost.exe" /t /f
%SystemRoot%\superUser64.exe /ws "%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile $env:PSModulePath='%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules'; Rename-Item -Path "%KOS_SMEH%\StartMenuExperienceHost.exe" -NewName "StartMenuExperienceHost.old"
:: superUser waits for the rename: read back once.
if not exist "!KOS_SMEH!\StartMenuExperienceHost.old" call "%KOS_LIB%" --lib :KOSLog "start-menu" "WARN" "1" "Windows' Start menu could not be renamed away" "409"
:: Windows' quick settings go the same way, as the toolbox's KOS Start choice does: KOS Start has its own panel. Windows starts ShellHost.exe
:: again as soon as it ends, so it is ended before and after.
set "KOS_SHOST=%windir%\System32\ShellHost"
if exist "!KOS_SHOST!.exe" (
    %SystemRoot%\superUser64.exe /ws taskkill.exe /im "ShellHost.exe" /f
    %SystemRoot%\superUser64.exe /ws "%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile $env:PSModulePath='%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules'; Move-Item -Force -Path "!KOS_SHOST!.exe" -Destination "!KOS_SHOST!.old"
    %SystemRoot%\superUser64.exe /ws taskkill.exe /im "ShellHost.exe" /f
    if exist "!KOS_SHOST!.exe" call "%KOS_LIB%" --lib :KOSLog "quick-settings" "WARN" "1" "Windows' quick settings could not be renamed away" "409"
)

exit /b 0
