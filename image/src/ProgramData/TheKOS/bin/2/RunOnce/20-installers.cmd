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

:: Open-Shell
echo [K?] Open-Shell
start /wait "" "%programdata%\TheKOS\bin\1\OpenShellSetup_4_4_198.exe" /qn ADDLOCAL=StartMenu
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "open-shell" "!KOS_RC!" "206" "Open-Shell installer"
timeout /t 2 /nobreak >NUL 2>&1
"%programfiles%\Open-Shell\StartMenu.exe" -xml "%programdata%\TheKOS\bin\2\config.xml"
PowerRun.exe /SW:0 taskkill.exe /im "StartMenuExperienceHost.exe" /t /f
PowerRun.exe /SW:0 powershell.exe Rename-Item -Path "%windir%\SystemApps\Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy\StartMenuExperienceHost.exe" -NewName "StartMenuExperienceHost.old"

exit /b 0
