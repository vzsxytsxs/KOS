Set WshShell = CreateObject("WScript.Shell")
' The folder is this file's own, not the ProgramData variable, which a user can override in HKCU\Environment: this runs elevated.
dir = Left(WScript.ScriptFullName, InStrRev(WScript.ScriptFullName, "\"))
' The same for windir and SystemRoot: the scripts below run %SystemRoot%\superUser64.exe as TrustedInstaller, so both come from Windows itself.
win = CreateObject("Scripting.FileSystemObject").GetSpecialFolder(0).Path
Set env = WshShell.Environment("Process")
env("windir") = win
env("SystemRoot") = win
WshShell.Run """" & dir & "cleanup.cmd""", 0, False
WshShell.Run """" & dir & "startuptweaks.cmd""", 0, False