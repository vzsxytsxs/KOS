#pragma once
// Every text KOS Start shows (English), in one place: the shell's texts live with the shell's code.
namespace KosStart::Text
{
    inline const wchar_t* SearchShort = L"Search";
    inline const wchar_t* SearchLong = L"Search apps, settings and files";
    inline const wchar_t* Pinned = L"Pinned";
    inline const wchar_t* AllApps = L"All apps";
    inline const wchar_t* Back = L"Back";
    inline const wchar_t* Quick = L"Quick";
    inline const wchar_t* Folders = L"Folders";
    inline const wchar_t* Recent = L"Recent";
    inline const wchar_t* RecentOff = L"Recent files are off in Windows";
    inline const wchar_t* RecentTurnOn = L"Turn on";
    inline const wchar_t* NoResults = L"No results";
    inline const wchar_t* FilesOff = L"File search needs Windows Search indexing, which is off";
    inline const wchar_t* FilesTurnOn = L"Turn on in KOS Toolbox";
    inline const wchar_t* Apps = L"Apps", * Settings = L"Settings", * FoldersGroup = L"Folders", * Files = L"Files";
    inline const wchar_t* Pin = L"Pin to Start", * Unpin = L"Unpin from Start";
    inline const wchar_t* AddFolder = L"Add a folder", * RemoveFolder = L"Remove from Start", * PickFolder = L"Add a folder to KOS Start";
    inline const wchar_t* Commands = L"Command", * RunAdmin = L"Run as administrator";
    inline const wchar_t* Games = L"Games", * GameDetail = L"Game \u00B7 "; // the detail is followed by the launcher's name

    inline const wchar_t* Wifi = L"Wi-Fi", * Bluetooth = L"Bluetooth", * Volume = L"Volume", * KosState = L"KOS state", * Gamemode = L"Gamemode";
    inline const wchar_t* On = L"On", * Off = L"Off", * Muted = L"Muted", * NotAvailable = L"Not available";
    inline const wchar_t* BluetoothOffInToolbox = L"Bluetooth is off in KOS Toolbox";
    inline const wchar_t* GamemodeNeedsGovernor = L"Needs KOS Governor running";
    inline const wchar_t* KosAsSet = L"KOS state as set", * KosNotChecked = L"KOS state not checked", * KosWindowsChanged = L"Windows changed since the last KOS check";
    inline const wchar_t* KosChangedFormat = L"%d KOS settings changed";

    inline const wchar_t* Lock = L"Lock", * SignOut = L"Sign out", * Sleep = L"Sleep", * Restart = L"Restart", * ShutDown = L"Shut down", * Power = L"Power";

    struct Setting { const wchar_t* Name; const wchar_t* Uri; const wchar_t* Keys; };
    /// Windows settings the search finds (ms-settings: pages; opening one never leaves the PC).
    inline const Setting SettingsPages[] = {
        { L"Bluetooth & devices", L"ms-settings:bluetooth", L"bluetooth bt devices pair" },
        { L"Display", L"ms-settings:display", L"screen monitor resolution refresh hz scale" },
        { L"Sound", L"ms-settings:sound", L"audio output input volume speakers microphone" },
        { L"Wi-Fi", L"ms-settings:network-wifi", L"wifi wireless network" },
        { L"Network & internet", L"ms-settings:network", L"ethernet internet proxy vpn" },
        { L"Windows Update", L"ms-settings:windowsupdate", L"update patch" },
        { L"Default apps", L"ms-settings:defaultapps", L"browser default open with" },
        { L"Installed apps", L"ms-settings:appsfeatures", L"uninstall programs apps" },
        { L"Mouse", L"ms-settings:mousetouchpad", L"pointer sensitivity cursor" },
        { L"Keyboard", L"ms-settings:keyboard", L"typing language input" },
        { L"Power & battery", L"ms-settings:powersleep", L"energy sleep battery" },
        { L"Graphics", L"ms-settings:display-advancedgraphics", L"gpu hags vrr" },
        { L"Game Mode", L"ms-settings:gaming-gamemode", L"game gaming" },
        { L"Personalization", L"ms-settings:personalization", L"background wallpaper theme colors" },
        { L"Taskbar", L"ms-settings:taskbar", L"tray start" },
        { L"Date & time", L"ms-settings:dateandtime", L"clock time zone" },
        { L"Storage", L"ms-settings:storagesense", L"disk space cleanup" },
        { L"Notifications", L"ms-settings:notifications", L"alerts focus" },
        { L"Privacy & security", L"ms-settings:privacy", L"permissions camera location" },
        { L"Accounts", L"ms-settings:yourinfo", L"user account sign-in" },
        { L"About", L"ms-settings:about", L"system pc name specs version" },
        { L"Printers & scanners", L"ms-settings:printers", L"print printer scanner" },
    };
}
