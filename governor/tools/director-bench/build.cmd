@echo off
set "PATH=C:\Program Files (x86)\Microsoft Visual Studio\Installer;%PATH%"
for /f "usebackq delims=" %%i in (`vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VS=%%i"
if not defined VS echo Visual Studio Build Tools (C++) not found & exit /b 1
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul
set "OUT=%~1"
if not defined OUT set "OUT=%~dp0bin"
if not exist "%OUT%" mkdir "%OUT%"
cl /nologo /O2 /W4 /EHsc /std:c++17 "%~dp0director-bench.cpp" /Fo"%OUT%\\" /Fe"%OUT%\director-bench.exe" /link d3d11.lib d3dcompiler.lib dxgi.lib user32.lib || exit /b 1
cl /nologo /O2 /W4 /EHsc /std:c++17 /DLOAD_EXE "%~dp0director-bench.cpp" /Fo"%OUT%\load.obj" /Fe"%OUT%\director-bench-load.exe" || exit /b 1
