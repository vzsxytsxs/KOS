:: KOS post-setup module 76-edge (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "76-edge"

echo [K?] MS-Edge Remover
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v "MicrosoftEdgeAutoLaunch_C09E690C3F322367E058F9F0FC90C11A" /f >NUL 2>&1
reg delete "HKLM\Software\Microsoft\Windows NT\CurrentVersion\Schedule\TaskCache\Tree\Microsoft\Windows\UpdateOrchestrator\USO_UxBroker" /f >NUL 2>&1
:: The build may have already removed Edge, Edge Update and WebView2 from the image (edge-webview2 extra): without them there is nothing to remove
set "KOS_EDGE="
for %%d in ("%ProgramFiles(x86)%\Microsoft\Edge\Application" "%ProgramFiles(x86)%\Microsoft\EdgeUpdate" "%ProgramFiles(x86)%\Microsoft\EdgeWebView\Application") do if exist "%%~d\*" set "KOS_EDGE=1"
if defined KOS_EDGE (
    call "%programdata%\TheKOS\bin\3\edge-webview.cmd"
    set "KOS_RC=!errorlevel!"
    call "%KOS_LIB%" --lib :KOSResult "edge-webview" "!KOS_RC!" "403" "Edge/WebView script invocation; exit code is not a postcondition"
) else (
    call "%KOS_LIB%" --lib :KOSLog "edge-webview" "INFO" "0" "Edge, Edge Update and WebView2 already removed from the image" "0"
)

exit /b 0
