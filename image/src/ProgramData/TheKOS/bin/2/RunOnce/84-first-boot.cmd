:: KOS post-setup module 84-first-boot (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "84-first-boot"

:: The KOS apps are in the image (Program Files\KOS, put there by the build). KOS Engine starts at sign-in, as KOS Setup does by default
:: (a scheduled task the engine creates; it is a native program and needs no runtime).
echo [K?] KOS Engine at sign-in
"%ProgramFiles%\KOS\engine\KosEngine.exe" --setup sign-in on >nul 2>&1
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "engine-sign-in" "!KOS_RC!" "216" "KOS Engine sign-in task"

:: KOS Photos (a native program too) in "Open with", in Settings > Apps > Default apps and in the Start menu, as KOS Setup does when it
:: installs it: it writes them itself. It doesn't become the app that opens any type.
echo [K?] KOS Photos in "Open with"
"%ProgramFiles%\KOS\photos\KosPhotos.exe" --register >nul 2>&1
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "photos-register" "!KOS_RC!" "219" "KOS Photos in Open with and the Start menu"

:: KOS Video, the same way. On this image it opens video files by default (the build's default app associations), not by anything written here.
echo [K?] KOS Video in "Open with"
"%ProgramFiles%\KOS\video\KosVideo.exe" --register >nul 2>&1
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "video-register" "!KOS_RC!" "220" "KOS Video in Open with and the Start menu"

:: KOS Tasks' shortcut in the Start menu, the same way.
echo [K?] KOS Tasks in the Start menu
"%ProgramFiles%\KOS\tasks\KosTasks.exe" --register >nul 2>&1
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "tasks-register" "!KOS_RC!" "223" "KOS Tasks in the Start menu"

:: Microsoft's .NET 8 Desktop Runtime, which the other KOS apps need: its license keeps it out of the image, so it is downloaded here (pinned
:: link and SHA-256). Without a network now, first-boot.ps1 offers it again at the next sign-in.
echo [K?] .NET 8 Desktop Runtime
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%ProgramData%\TheKOS\bin\3\dotnet-runtime.ps1" -Install >"!KOS_LOG_DIR!\dotnet-runtime.log" 2>&1
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "dotnet-runtime" "!KOS_RC!" "217" ".NET 8 Desktop Runtime"

:: Microsoft's Visual C++ and DirectX runtimes: not in the image either, downloaded here (pinned links and SHA-256). Without a network now,
:: first-boot.ps1 tries again at the next sign-in.
echo [K?] Visual C++ and DirectX runtimes
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%ProgramData%\TheKOS\bin\3\game-runtimes.ps1" -Install >"!KOS_LOG_DIR!\game-runtimes.log" 2>&1
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "game-runtimes" "!KOS_RC!" "222" "Visual C++ and DirectX runtimes"

:: The first-boot assistant (KOS Toolbox) at the first sign-in after the restart at the end of RunOnce.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%ProgramData%\TheKOS\bin\3\first-boot.ps1" -Register >nul 2>&1
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "first-boot" "!KOS_RC!" "218" "First-boot assistant at the next sign-in"
cls

exit /b 0
