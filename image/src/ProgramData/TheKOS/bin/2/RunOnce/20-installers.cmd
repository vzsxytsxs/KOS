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

:: KOS Start is the Start menu (KOS Engine starts it at sign-in; KOS Toolbox: Windows > Visuals > Start menu). Windows' own Start menu stays
:: installed behind it and opens whenever KOS Start can't. Open-Shell is no longer in the image: the toolbox installs it on demand.
Reg.exe add "HKCU\Software\TheKOS\Start" /v "Enabled" /t REG_DWORD /d "1" /f >nul 2>&1

exit /b 0
