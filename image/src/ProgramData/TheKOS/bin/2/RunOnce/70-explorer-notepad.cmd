:: KOS post-setup module 70-explorer-notepad (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "70-explorer-notepad"

:: KnownDLLs
echo [K?] KnownDLLs
powerrun /SW:0 Reg.exe delete "HKLM\System\CurrentControlSet\Control\Session Manager\KnownDLLs" /v "_wow64win" /f > NUL 2>&1
powerrun /SW:0 Reg.exe delete "HKLM\System\CurrentControlSet\Control\Session Manager\KnownDLLs" /v "_wowarmhw" /f > NUL 2>&1
powerrun /SW:0 Reg.exe delete "HKLM\System\CurrentControlSet\Control\Session Manager\KnownDLLs" /v "_wow64" /f > NUL 2>&1
powerrun /SW:0 Reg.exe delete "HKLM\System\CurrentControlSet\Control\Session Manager\KnownDLLs" /v "_wow64cpu" /f > NUL 2>&1

:: CSRSS to high priority / io (RESPONSIBLE FOR RAW INPUT)
:: Left off: Windows ignores PerfOptions for csrss (it already runs at High, base 13; Realtime changed no thread in a 26H2 test).
:: echo [K?] CSRSS -> High Priority
:: Reg.exe add "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\csrss.exe\PerfOptions" /v "CpuPriorityClass" /t REG_DWORD /d "3" /f > NUL 2>&1
:: Reg.exe add "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\csrss.exe\PerfOptions" /v "IoPriority" /t REG_DWORD /d "3" /f > NUL 2>&1

:: Windows Explorer Slows Down Indexing
:: https://youtu.be/ctMyvJsBSzI?t=1172
echo [K?] Windows Explorer Slows Down Indexing
reg delete "HKEY_CURRENT_USER\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\BagMRU" /f 
reg delete "HKEY_CURRENT_USER\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags" /f 
reg add "HKEY_CURRENT_USER\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags\AllFolders\Shell" /v "FolderType" /t REG_SZ /d "NotSpecified" /f > NUL 2>&1

:: wallpaper: the only one in the image (prepareiso removes the others)
reg add "HKCU\Control Panel\Desktop" /v "Wallpaper" /t REG_SZ /d "%windir%\Web\Wallpaper\Windows\img0.jpg" /f >nul 2>&1
reg add "HKCU\Control Panel\Desktop" /v "WallpaperStyle" /t REG_SZ /d "10" /f >nul 2>&1
reg add "HKCU\Control Panel\Desktop" /v "TileWallpaper" /t REG_SZ /d "0" /f >nul 2>&1

:: classic notepad.exe registration (the new Notepad is removed from the image by prepareiso)
call "%programdata%\TheKOS\Setup\6-Misc\Restore Classic Notepad.bat" <nul >nul 2>&1

:: Notepad++: dark mode, no restored tabs, default text editor
echo [K?] Notepad++ config
md "%appdata%\Notepad++" >nul 2>&1
copy /y "%programdata%\TheKOS\bin\2\notepadpp-config.xml" "%appdata%\Notepad++\config.xml" >nul 2>&1
powershell -NoProfile -ExecutionPolicy Bypass -File "%programdata%\TheKOS\bin\2\NotepadPP-SetDefaults.ps1"
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "notepadpp-defaults" "!KOS_RC!" "405" "Notepad++ as the default text editor"

exit /b 0
