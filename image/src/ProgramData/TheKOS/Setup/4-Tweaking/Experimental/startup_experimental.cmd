@echo off
:: PowerShell started from here loads modules only from Windows' folders, never from the user's (an elevated one would run them).
set "PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules"

:: services
sc stop UserManager
sc stop ProfSvc
sc stop sppsvc

:: winlogon normal priority (already set in registry)
wmic process where name="winlogon.exe" call setpriority 32

:: affinity
:: https://bitsum.com/tools/cpu-affinity-calculator/
set affinity=
if defined affinity (
    if not %affinity% GTR 0 goto done
    PowerShell -NoLogo -NoProfile -NonInteractive -Command "get-process dwm,audiodg,lsass,svchost | ForEach-Object {$.ProcessorAffinity=%affinity%}"
) 

:done
exit


