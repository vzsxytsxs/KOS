Set WshShell = CreateObject("WScript.Shell")
' The folder is this file's own, not the ProgramData variable, which a user can override in HKCU\Environment: this runs elevated.
dir = Left(WScript.ScriptFullName, InStrRev(WScript.ScriptFullName, "\"))
WshShell.Run """" & dir & "cleanup.cmd""", 0, False
WshShell.Run """" & dir & "startuptweaks.cmd""", 0, False