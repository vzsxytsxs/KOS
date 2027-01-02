@echo off
rem Builds KosShell.dll into shell\bin (x64, static CRT, C++/WinRT from the Windows SDK): the taskbar (KosShell.cpp) and the dark
rem classic apps (KosDark.cpp, DarkPaint.cpp, DarkPage.cpp), the folder fix (KosFolders.cpp) and the context menu icons (KosMenus.cpp). Needs Visual Studio 2022 Build Tools (C++ workload).
rem "build.cmd probe": the test build, into shell\bin\probe: it logs to %TEMP%\KosShell-probe.txt and takes a few scrollbar track
rem rectangles of any XAML process as its parts, so the loading, the tree callbacks and the switch can be checked without the taskbar.
rem Also KOS Start (start\): KosStart.exe, the menu (no .NET), and KosStartCore.dll, its config and search logic for the xUnit tests.
rem The VM failure builds, into shell\bin\<mode>: "startprobe" (KOS Start's hook logs to %TEMP%\KosStart-hook.txt), "startunknown" (the
rem Start button is never recognized: an unknown Explorer), "startnoforward" (the hook never hands a press to KosStart.exe).
setlocal
set VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe
for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -products * -property installationPath`) do set VS=%%i
if not defined VS (echo Visual Studio Build Tools not found & exit /b 1)
set PATH=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer;%PATH%
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul
set OUT=%~dp0bin
set DEFS=
if /i "%~1"=="probe" (set OUT=%~dp0bin\probe& set DEFS=/DKOS_SHELL_PROBE)
if /i "%~1"=="startprobe" (set OUT=%~dp0bin\startprobe& set DEFS=/DKOS_START_PROBE)
if /i "%~1"=="startunknown" (set OUT=%~dp0bin\startunknown& set DEFS=/DKOS_START_PROBE /DKOS_START_TEST_UNKNOWN)
if /i "%~1"=="startnoforward" (set OUT=%~dp0bin\startnoforward& set DEFS=/DKOS_START_PROBE /DKOS_START_TEST_NOFORWARD)
if not exist "%OUT%" mkdir "%OUT%"
rem The flags every cl line shares (not named CL or _CL_: cl.exe reads those variables itself). CFGLINK turns Control Flow Guard on
rem for the compiler and starts the linker options with it, so each line's own linker options follow it.
set CXXFLAGS=/O2 /MT /EHsc /W4 /std:c++20 /permissive-
set CFGLINK=/guard:cf /link /guard:cf
rem C++20 because C++/WinRT needs the coroutine header (the old experimental/coroutine was removed from the newest MSVC); the shared_ptr atomic functions the code uses are only deprecated there, not removed.
cl /nologo %DEFS% /D_SILENCE_CXX20_OLD_SHARED_PTR_ATOMIC_SUPPORT_DEPRECATION_WARNING %CXXFLAGS% /LD "%~dp0KosShell.cpp" "%~dp0KosDark.cpp" "%~dp0DarkPaint.cpp" "%~dp0DarkPage.cpp" "%~dp0KosFolders.cpp" "%~dp0KosMenus.cpp" "%~dp0KosStartHook.cpp" /Fe"%OUT%\KosShell.dll" /Fo"%OUT%\\" %CFGLINK% /DEF:"%~dp0KosShell.def" windowsapp.lib user32.lib gdi32.lib ole32.lib oleaut32.lib uxtheme.lib dwmapi.lib comctl32.lib advapi32.lib usp10.lib msimg32.lib || exit /b 1
if not exist "%OUT%\start" mkdir "%OUT%\start"
if not exist "%OUT%\core" mkdir "%OUT%\core"
cl /nologo %DEFS% %CXXFLAGS% "%~dp0start\KosStart.cpp" "%~dp0start\StartCore.cpp" /Fe"%OUT%\KosStart.exe" /Fo"%OUT%\start\\" %CFGLINK% /SUBSYSTEM:WINDOWS windowsapp.lib user32.lib gdi32.lib dwmapi.lib d2d1.lib dwrite.lib windowscodecs.lib ole32.lib oleaut32.lib shell32.lib wlanapi.lib powrprof.lib comctl32.lib secur32.lib advapi32.lib wtsapi32.lib shlwapi.lib || exit /b 1
cl /nologo %CXXFLAGS% /LD "%~dp0start\StartCore.cpp" /Fe"%OUT%\KosStartCore.dll" /Fo"%OUT%\core\\" %CFGLINK% windowsapp.lib user32.lib advapi32.lib || exit /b 1
rem KOS Replay (replay\): the engine's instant replay process (Windows' capture, the GPU's hardware encoder through Media Foundation), and
rem KosReplayCore.dll, its ring buffers, timeline and command line for the xUnit tests. No network library is linked.
if not exist "%OUT%\replay" mkdir "%OUT%\replay"
if not exist "%OUT%\replaycore" mkdir "%OUT%\replaycore"
cl /nologo %CXXFLAGS% "%~dp0replay\KosReplay.cpp" "%~dp0replay\ReplayCore.cpp" /Fe"%OUT%\KosReplay.exe" /Fo"%OUT%\replay\\" %CFGLINK% /SUBSYSTEM:WINDOWS /DEPENDENTLOADFLAG:0x800 /DELAYLOAD:d3d11.dll /DELAYLOAD:dxgi.dll /DELAYLOAD:mfplat.dll /DELAYLOAD:mfreadwrite.dll /DELAYLOAD:mmdevapi.dll windowsapp.lib d3d11.lib dxgi.lib mfplat.lib mfuuid.lib mfreadwrite.lib mmdevapi.lib ole32.lib user32.lib shell32.lib propsys.lib delayimp.lib || exit /b 1
cl /nologo %CXXFLAGS% /LD "%~dp0replay\ReplayCore.cpp" /Fe"%OUT%\KosReplayCore.dll" /Fo"%OUT%\replaycore\\" %CFGLINK% || exit /b 1
rem KOS Bar (bar\): the taskbar widget, off by default (now playing, readings, batteries), a layered child of the taskbar; the engine starts it
rem and hands it a read-only section. KosBarCore.dll: its block parsing, placement, settings and the drawing of a device's icon (BarDrawTest.cpp) for the xUnit tests. No network library is linked.
rem The manifest declares Windows 10: without it Windows never creates a layered child window.
if not exist "%OUT%\bar" mkdir "%OUT%\bar"
if not exist "%OUT%\barcore" mkdir "%OUT%\barcore"
cl /nologo %CXXFLAGS% "%~dp0bar\KosBar.cpp" "%~dp0bar\BarCore.cpp" /Fe"%OUT%\KosBar.exe" /Fo"%OUT%\bar\\" %CFGLINK% /SUBSYSTEM:WINDOWS /DEPENDENTLOADFLAG:0x800 /MANIFEST:EMBED /MANIFESTINPUT:"%~dp0bar\KosBar.manifest" windowsapp.lib user32.lib gdi32.lib d2d1.lib dwrite.lib windowscodecs.lib ole32.lib oleaut32.lib oleacc.lib shell32.lib shcore.lib advapi32.lib || exit /b 1
cl /nologo %CXXFLAGS% /LD "%~dp0bar\BarCore.cpp" "%~dp0bar\BarDrawTest.cpp" /Fe"%OUT%\KosBarCore.dll" /Fo"%OUT%\barcore\\" %CFGLINK% windowsapp.lib user32.lib gdi32.lib d2d1.lib dwrite.lib advapi32.lib || exit /b 1
rem KOS Couch (couch\): couch mode, a full-screen app for a controller (the library's games, the PC's basics). The engine starts it hidden while
rem couch mode is on and talks to it over two pipes; it asks for no elevation (its manifest). KosCouchCore.dll: its model, layout, engine lines
rem and the drawing of a scene to a PNG (CouchTest.cpp) for the xUnit tests. No network library is linked. KosCouch.exe alone has KOS Video's
rem playing (video\Player.cpp, Windows' Media Engine) for a clip in the viewer; Media Foundation is loaded late, when a clip is opened, and
rem then Windows brings its own modules into that process, ws2_32.dll among them (governor\README.md, Captures): none is linked here.
if not exist "%OUT%\couch" mkdir "%OUT%\couch"
if not exist "%OUT%\couchcore" mkdir "%OUT%\couchcore"
rc /nologo /fo "%OUT%\couch\KosCouch.res" "%~dp0couch\KosCouch.rc" || exit /b 1
cl /nologo %CXXFLAGS% "%~dp0couch\KosCouch.cpp" "%~dp0couch\CouchCore.cpp" "%~dp0couch\CouchDraw.cpp" "%~dp0start\StartCore.cpp" "%~dp0video\Player.cpp" "%OUT%\couch\KosCouch.res" /Fe"%OUT%\KosCouch.exe" /Fo"%OUT%\couch\\" %CFGLINK% /SUBSYSTEM:WINDOWS /DEPENDENTLOADFLAG:0x800 /MANIFEST:EMBED /MANIFESTINPUT:"%~dp0couch\KosCouch.manifest" /DELAYLOAD:mfplat.dll windowsapp.lib user32.lib gdi32.lib dwmapi.lib d2d1.lib d3d11.lib dwrite.lib windowscodecs.lib mfplat.lib mfuuid.lib ole32.lib oleaut32.lib shell32.lib advapi32.lib winmm.lib delayimp.lib || exit /b 1
cl /nologo %CXXFLAGS% /LD "%~dp0couch\CouchCore.cpp" "%~dp0couch\CouchDraw.cpp" "%~dp0couch\CouchTest.cpp" "%~dp0start\StartCore.cpp" /Fe"%OUT%\KosCouchCore.dll" /Fo"%OUT%\couchcore\\" %CFGLINK% windowsapp.lib user32.lib advapi32.lib d2d1.lib dwrite.lib windowscodecs.lib ole32.lib shell32.lib gdi32.lib || exit /b 1
rem KOS Photos and KOS Video (photos\, video\) share media\: saving (a copy beside the original, or a checked replace of it), the notice
rem inside the window, the theme's colors and the option to open without administrator rights (Token.cpp). KosMediaCore.dll: the saving
rem and that option, for the xUnit tests (their functions are exported by the DLL alone: KOS_MEDIA_EXPORTS).
if not exist "%OUT%\mediacore" mkdir "%OUT%\mediacore"
cl /nologo %CXXFLAGS% /DKOS_MEDIA_EXPORTS /LD "%~dp0media\Save.cpp" "%~dp0media\Token.cpp" /Fe"%OUT%\KosMediaCore.dll" /Fo"%OUT%\mediacore\\" %CFGLINK% advapi32.lib || exit /b 1
rem KOS Photos (photos\): the photo viewer, with a drawing mode and the removal of a photo's metadata. KosPhotosCore.dll: what it does
rem without a window (the metadata walkers, the drawing, the codecs, the view), for the xUnit tests (exported by the DLL alone:
rem KOS_PHOTOS_EXPORTS). No network library is linked.
if not exist "%OUT%\photoscore" mkdir "%OUT%\photoscore"
cl /nologo %CXXFLAGS% /DKOS_PHOTOS_EXPORTS /LD "%~dp0photos\Meta.cpp" "%~dp0photos\Draw.cpp" "%~dp0photos\Codec.cpp" "%~dp0photos\Register.cpp" /Fe"%OUT%\KosPhotosCore.dll" /Fo"%OUT%\photoscore\\" %CFGLINK% windowsapp.lib user32.lib gdi32.lib ole32.lib oleaut32.lib windowscodecs.lib shell32.lib advapi32.lib || exit /b 1
rem KosPhotos.exe: the window (KosPhotos.cpp) over the same sources and media\'s, with KOS's icon. It asks for no elevation (its manifest).
if not exist "%OUT%\photos" mkdir "%OUT%\photos"
rc /nologo /fo "%OUT%\photos\KosPhotos.res" "%~dp0photos\KosPhotos.rc" || exit /b 1
cl /nologo %CXXFLAGS% "%~dp0photos\KosPhotos.cpp" "%~dp0photos\Meta.cpp" "%~dp0photos\Draw.cpp" "%~dp0photos\Codec.cpp" "%~dp0photos\Register.cpp" "%~dp0media\Save.cpp" "%~dp0media\Token.cpp" "%OUT%\photos\KosPhotos.res" /Fe"%OUT%\KosPhotos.exe" /Fo"%OUT%\photos\\" %CFGLINK% /SUBSYSTEM:WINDOWS /DEPENDENTLOADFLAG:0x800 /MANIFEST:EMBED /MANIFESTINPUT:"%~dp0photos\KosPhotos.manifest" windowsapp.lib user32.lib gdi32.lib d2d1.lib dwrite.lib windowscodecs.lib ole32.lib oleaut32.lib shell32.lib shlwapi.lib dwmapi.lib comctl32.lib advapi32.lib || exit /b 1
rem KOS Photos is a part of KOS Setup of its own (as KOS Toolbox or KOS Firewall are), and that part is this exe alone: the plain build
rem puts it in photos\publish\win-x64, where the release script, the /publish skill and the image build take each part from.
if "%~1"=="" (
  if not exist "%~dp0..\photos\publish\win-x64" mkdir "%~dp0..\photos\publish\win-x64"
  copy /y "%OUT%\KosPhotos.exe" "%~dp0..\photos\publish\win-x64\" >nul || exit /b 1
)
rem KOS Video (video\): the video player. KosVideoCore.dll: its reading of an MP4's boxes, the plan of a cut, the list of what the
rem metadata cleaner removes and the cut itself (Edit.cpp, through Windows' Media Foundation, loaded only when a cut is made), for the
rem xUnit tests, with its registration for "Open with" (Register.cpp); EditTestClip.cpp writes the video those tests cut; OpenProbe.cpp
rem opens a file the way the app does (Player.cpp too), for the test that nothing in a file makes Windows go to the network. No network library is linked.
if not exist "%OUT%\videocore" mkdir "%OUT%\videocore"
cl /nologo %CXXFLAGS% /DKOS_VIDEO_EXPORTS /LD "%~dp0video\VideoCore.cpp" "%~dp0video\Subtitles.cpp" "%~dp0video\Embedded.cpp" "%~dp0video\Edit.cpp" "%~dp0video\EditTestClip.cpp" "%~dp0video\Register.cpp" "%~dp0video\Player.cpp" "%~dp0video\OpenProbe.cpp" /Fe"%OUT%\KosVideoCore.dll" /Fo"%OUT%\videocore\\" %CFGLINK% /DELAYLOAD:d3d11.dll /DELAYLOAD:mfplat.dll /DELAYLOAD:mfreadwrite.dll d3d11.lib mfplat.lib mfuuid.lib mfreadwrite.lib ole32.lib oleaut32.lib shell32.lib advapi32.lib delayimp.lib || exit /b 1
rem KosVideo.exe: the window (KosVideo.cpp) and the playing (Player.cpp, Windows' Media Engine) over the same sources and media\'s, with
rem KOS's icon. It asks for no elevation (its manifest). Media Foundation is loaded late, so a Windows without it gets a window that says so.
if not exist "%OUT%\video" mkdir "%OUT%\video"
rc /nologo /fo "%OUT%\video\KosVideo.res" "%~dp0video\KosVideo.rc" || exit /b 1
cl /nologo %CXXFLAGS% "%~dp0video\KosVideo.cpp" "%~dp0video\Subtitles.cpp" "%~dp0video\Embedded.cpp" "%~dp0video\Player.cpp" "%~dp0video\VideoCore.cpp" "%~dp0video\Edit.cpp" "%~dp0video\Register.cpp" "%~dp0media\Save.cpp" "%~dp0media\Token.cpp" "%OUT%\video\KosVideo.res" /Fe"%OUT%\KosVideo.exe" /Fo"%OUT%\video\\" %CFGLINK% /SUBSYSTEM:WINDOWS /DEPENDENTLOADFLAG:0x800 /MANIFEST:EMBED /MANIFESTINPUT:"%~dp0video\KosVideo.manifest" /DELAYLOAD:mfplat.dll /DELAYLOAD:mfreadwrite.dll user32.lib gdi32.lib d3d11.lib dxgi.lib d2d1.lib dwrite.lib mfplat.lib mfuuid.lib mfreadwrite.lib ole32.lib oleaut32.lib shell32.lib shlwapi.lib dwmapi.lib comctl32.lib advapi32.lib windowsapp.lib delayimp.lib || exit /b 1
rem KOS Video is a part of KOS Setup of its own, and that part is this exe alone: the plain build puts it in video\publish\win-x64,
rem where the release script, the /publish skill and the image build take each part from.
if "%~1"=="" (
  if not exist "%~dp0..\video\publish\win-x64" mkdir "%~dp0..\video\publish\win-x64"
  copy /y "%OUT%\KosVideo.exe" "%~dp0..\video\publish\win-x64\" >nul || exit /b 1
)
rem KOS Tasks (tasks\): the task manager. It opens a process only for an action the user asks for, and asks for no elevation (its manifest). KosTasksCore.dll: Windows'
rem process list read out of its buffer, the CPU and GPU arithmetic, the groups, the tree and the order, for the xUnit tests (exported by
rem the DLL alone: KOS_TASKS_EXPORTS). No network library is linked: iphlpapi only counts what the network adapters carried.
if not exist "%OUT%\taskscore" mkdir "%OUT%\taskscore"
cl /nologo %CXXFLAGS% /DKOS_TASKS_EXPORTS /LD "%~dp0tasks\TasksCore.cpp" "%~dp0tasks\Details.cpp" "%~dp0tasks\Services.cpp" "%~dp0tasks\Register.cpp" /Fe"%OUT%\KosTasksCore.dll" /Fo"%OUT%\taskscore\\" %CFGLINK% ole32.lib shell32.lib advapi32.lib || exit /b 1
if not exist "%OUT%\tasks" mkdir "%OUT%\tasks"
rc /nologo /fo "%OUT%\tasks\KosTasks.res" "%~dp0tasks\KosTasks.rc" || exit /b 1
cl /nologo %CXXFLAGS% "%~dp0tasks\KosTasks.cpp" "%~dp0tasks\Sampler.cpp" "%~dp0tasks\TasksCore.cpp" "%~dp0tasks\Details.cpp" "%~dp0tasks\Actions.cpp" "%~dp0tasks\Startup.cpp" "%~dp0tasks\Services.cpp" "%~dp0tasks\Traffic.cpp" "%~dp0tasks\Register.cpp" "%OUT%\tasks\KosTasks.res" /Fe"%OUT%\KosTasks.exe" /Fo"%OUT%\tasks\\" %CFGLINK% /SUBSYSTEM:WINDOWS /DEPENDENTLOADFLAG:0x800 /MANIFEST:EMBED /MANIFESTINPUT:"%~dp0tasks\KosTasks.manifest" /DELAYLOAD:pdh.dll /DELAYLOAD:dxgi.dll /DELAYLOAD:gdiplus.dll /DELAYLOAD:iphlpapi.dll /DELAYLOAD:wtsapi32.dll /DELAYLOAD:version.dll user32.lib gdi32.lib comctl32.lib uxtheme.lib dwmapi.lib gdiplus.lib dxgi.lib pdh.lib iphlpapi.lib wtsapi32.lib version.lib mincore.lib ole32.lib oleaut32.lib uuid.lib shell32.lib shlwapi.lib advapi32.lib ntdll.lib delayimp.lib || exit /b 1
rem KOS Tasks is a part of KOS Setup of its own, and that part is this exe alone (as KOS Photos and KOS Video).
if "%~1"=="" (
  if not exist "%~dp0..\tasks\publish\win-x64" mkdir "%~dp0..\tasks\publish\win-x64"
  copy /y "%OUT%\KosTasks.exe" "%~dp0..\tasks\publish\win-x64\" >nul || exit /b 1
)
rem KOS OCR (ocr\): reads the text in a screenshot, in a process of its own that the engine starts for one picture. Its library (ONNX Runtime)
rem and models are pinned in manifests\dependencies.json (engineOcr): fetched into bin\ocr when missing, checked against their SHA-256 on
rem every build. Beside them goes the Visual C++ runtime ONNX Runtime needs, from these Build Tools (the folder's name has their version),
rem only with a valid Microsoft signature. No network library is linked.
set CRT=
for /d %%d in ("%VCToolsRedistDir%x64\Microsoft.VC*.CRT") do set CRT=%%d
if "%~1"=="" (
  if not defined CRT (echo The Visual C++ runtime was not found in "%VCToolsRedistDir%x64" & exit /b 1)
  powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\scripts\restore-dependencies.ps1" -Download -Section engineOcr -ImageRoot "%OUT%\ocr" || exit /b 1
  if not exist "%OUT%\ocrobj" mkdir "%OUT%\ocrobj"
  cl /nologo %CXXFLAGS% /external:I "%OUT%\ocr\include" /external:W0 "%~dp0ocr\KosOcr.cpp" /Fe"%OUT%\ocr\KosOcr.exe" /Fo"%OUT%\ocrobj\\" %CFGLINK% /SUBSYSTEM:WINDOWS /DEPENDENTLOADFLAG:0x800 /MANIFEST:EMBED || exit /b 1
  for %%f in (msvcp140 msvcp140_1 vcruntime140 vcruntime140_1) do copy /y "%CRT%\%%f.dll" "%OUT%\ocr\" >nul || (echo %%f.dll was not copied from "%CRT%" & exit /b 1)
  powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0ocr\check-runtime.ps1" "%OUT%\ocr" || exit /b 1
  copy /y "%~dp0ocr\PaddleOCR-LICENSE.txt" "%OUT%\ocr\" >nul || exit /b 1
)
