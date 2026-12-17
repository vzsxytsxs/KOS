@echo off
rem Builds KosEqApo.dll and its test host into apo\bin (x64, static CRT). Needs Visual Studio 2022 Build Tools (C++ workload).
rem KOS Mic's noise suppression is RNNoise (BSD-3-Clause), compiled here from its pinned release: fetch-rnnoise.ps1 puts the release
rem tarball in apo\obj (downloaded from github.com only when missing, checked against the SHA-256 below every time; a mismatch stops
rem the build) and unpacks it fresh. Also KosMicCore.dll, the mic part's code for the xUnit tests (never shipped).
setlocal
set VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe
for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -products * -property installationPath`) do set VS=%%i
if not defined VS (echo Visual Studio Build Tools not found & exit /b 1)
set PATH=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer;%PATH%
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul
set OUT=%~dp0bin
set OBJ=%~dp0obj
set RN_VERSION=0.2
set RN_URL=https://github.com/xiph/rnnoise/releases/download/v0.2/rnnoise-0.2.tar.gz
set RN_SHA256=90FCE4B00B9FF24C08DBFE31B82FFD43BAE383D85C5535676D28B0A2B11C0D37
if not exist "%OUT%" mkdir "%OUT%"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0fetch-rnnoise.ps1" -Version %RN_VERSION% -Url %RN_URL% -Sha256 %RN_SHA256% -Out "%OBJ%" || exit /b 1
set RN=%OBJ%\rnnoise-%RN_VERSION%
if not exist "%OBJ%\rn" mkdir "%OBJ%\rn"
rem __SSE2__: every x64 CPU has SSE2, but MSVC doesn't define the macro, and without it RNNoise takes a path whose header its release lacks.
cl /nologo /c /O2 /MT /W1 /D__SSE2__ /I"%RN%\include" /I"%RN%\src" "%RN%\src\denoise.c" "%RN%\src\rnn.c" "%RN%\src\pitch.c" "%RN%\src\kiss_fft.c" "%RN%\src\celt_lpc.c" "%RN%\src\nnet.c" "%RN%\src\nnet_default.c" "%RN%\src\parse_lpcnet_weights.c" "%RN%\src\rnnoise_data.c" "%RN%\src\rnnoise_tables.c" /Fo"%OBJ%\rn\\" || exit /b 1
set RNOBJ="%OBJ%\rn\denoise.obj" "%OBJ%\rn\rnn.obj" "%OBJ%\rn\pitch.obj" "%OBJ%\rn\kiss_fft.obj" "%OBJ%\rn\celt_lpc.obj" "%OBJ%\rn\nnet.obj" "%OBJ%\rn\nnet_default.obj" "%OBJ%\rn\parse_lpcnet_weights.obj" "%OBJ%\rn\rnnoise_data.obj" "%OBJ%\rn\rnnoise_tables.obj"
rem The BSD license asks for its notice beside the binary: it ships next to KosEqApo.dll.
copy /y "%RN%\COPYING" "%OUT%\KosEqApo-RNNoise-COPYING.txt" >nul || exit /b 1
cl /nologo /O2 /MT /EHsc /W4 /std:c++17 /I"%RN%\include" /LD "%~dp0KosEqApo.cpp" %RNOBJ% /Fe"%OUT%\KosEqApo.dll" /Fo"%OUT%\\" /link /DEF:"%~dp0KosEqApo.def" audioeng.lib ole32.lib advapi32.lib || exit /b 1
cl /nologo /O2 /MT /EHsc /W4 /std:c++17 "%~dp0ApoHost.cpp" /Fe"%OUT%\ApoHost.exe" /Fo"%OUT%\\" /link ole32.lib advapi32.lib || exit /b 1
if not exist "%OUT%\core" mkdir "%OUT%\core"
cl /nologo /O2 /MT /EHsc /W4 /std:c++17 /DKOS_MIC_TEST /I"%RN%\include" /LD "%~dp0MicCore.cpp" %RNOBJ% /Fe"%OUT%\KosMicCore.dll" /Fo"%OUT%\core\\" || exit /b 1
