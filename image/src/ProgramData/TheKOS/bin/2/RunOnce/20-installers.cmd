:: KOS post-setup module 20-installers (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "20-installers"

:: installers
echo [K?] Visual C++
if "!KOS_LOG_ENABLED!"=="1" (
    call "%programdata%\TheKOS\bin\1\Visual-C-Runtimes-All-in-One-Jun-2026\install_all.bat" >"!KOS_LOG_DIR!\vc-runtime.log" 2>&1
) else (
    call "%programdata%\TheKOS\bin\1\Visual-C-Runtimes-All-in-One-Jun-2026\install_all.bat"
)
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "vc-runtime" "!KOS_RC!" "201" "Visual C++ installer"
cls

echo [K?] DirectX
if "!KOS_LOG_ENABLED!"=="1" (
    call "%programdata%\TheKOS\bin\1\DirectX\install.bat" >"!KOS_LOG_DIR!\directx.log" 2>&1
) else (
    call "%programdata%\TheKOS\bin\1\DirectX\install.bat"
)
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "directx" "!KOS_RC!" "202" "DirectX installer"
timeout /t 5 /nobreak >NUL 2>&1
cls

echo [K?] 7z
if "!KOS_LOG_ENABLED!"=="1" (
    msiexec.exe /i "%programdata%\TheKOS\bin\1\7z2602-x64.msi" /passive /norestart /l*v "!KOS_LOG_DIR!\7zip.msi.log" >nul 2>&1
) else (
    msiexec.exe /i "%programdata%\TheKOS\bin\1\7z2602-x64.msi" /passive /norestart
)
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "7zip" "!KOS_RC!" "203" "7-Zip installer"
if not exist "%programfiles%\7-Zip\7z.exe" call "%KOS_LIB%" --lib :KOSLog "7zip-postcheck" "WARN" "1" "7z.exe not found after installer" "408"
cls

echo [K?] VLC 
"%programdata%\TheKOS\bin\1\vlc-3.0.23-win64.exe" /L=1033 /S
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "vlc" "!KOS_RC!" "204" "VLC installer"
cls

echo [K?] Lightshot 
call "%programdata%\TheKOS\bin\1\lightshot.exe" /VERYSILENT /NORESTART
set "KOS_RC=!errorlevel!"
:: Its installer ends with 1 even after installing (seen on fresh installs): the program in place is what counts.
if exist "%ProgramFiles(x86)%\Skillbrains\lightshot\Lightshot.exe" set "KOS_RC=0"
call "%KOS_LIB%" --lib :KOSResult "lightshot" "!KOS_RC!" "205" "Lightshot installer"
cls

:: Open-Shell
echo [K?] Open-Shell
start /wait "" "%programdata%\TheKOS\bin\1\OpenShellSetup_4_4_198.exe" /qn ADDLOCAL=StartMenu
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "open-shell" "!KOS_RC!" "206" "Open-Shell installer"
timeout /t 2 /nobreak >NUL 2>&1
"%programfiles%\Open-Shell\StartMenu.exe" -xml "%programdata%\TheKOS\bin\2\config.xml"
PowerRun.exe /SW:0 taskkill.exe /im "StartMenuExperienceHost.exe" /t /f
PowerRun.exe /SW:0 powershell.exe Rename-Item -Path "%windir%\SystemApps\Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy\StartMenuExperienceHost.exe" -NewName "StartMenuExperienceHost.old"

:: Notepad++ (configured and set as the default text editor further down)
echo [K?] Notepad++
start /wait "" "%programdata%\TheKOS\bin\1\npp.8.9.8.1.Installer.x64.exe" /S
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "notepadpp" "!KOS_RC!" "207" "Notepad++ installer"
:: no "Edit with Notepad++" in the context menu: its Windows 11 entry is a package that breaks when AppXSvc is disabled.
:: Done here because AppXSvc still runs; the wait is for the installer's regsvr32, which may still be registering it.
timeout /t 5 /nobreak >nul 2>&1
regsvr32 /u /s "%programfiles%\Notepad++\contextMenu\NppShell.dll"
powershell.exe -NoProfile -Command "Get-AppxPackage -AllUsers NotepadPlusPlus | Remove-AppxPackage -AllUsers" >nul 2>&1
reg delete "HKLM\SOFTWARE\Classes\*\shell\ANotepad++64" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Classes\*\shellex\ContextMenuHandlers\ANotepad++64" /f >nul 2>&1
rmdir /s /q "%programfiles%\Notepad++\contextMenu" >nul 2>&1

exit /b 0
