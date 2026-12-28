// Which programs dark mode goes into: one rule for KOS Engine, which asks through the DarkTarget export before it loads the DLL
// anywhere (governor DarkApps.cs), and for the DLL itself, which asks again inside the process it finds itself in.
#pragma once
#include <windows.h>
#include <aclapi.h>
#include <sddl.h>

namespace dark
{
    enum Target { None = 0, Program = 1, ExplorerDialogs = 2 };

    /// Windows' own programs that never get the DLL, and why.
    struct Never { const wchar_t* name; const wchar_t* why; };
    inline constexpr Never Excluded[] =
    {
        { L"winlogon.exe", L"sign-in" }, { L"logonui.exe", L"sign-in" }, { L"consent.exe", L"UAC's question" }, { L"credentialuibroker.exe", L"asks for passwords" },
        { L"csrss.exe", L"Windows' core" }, { L"lsass.exe", L"Windows' core" }, { L"services.exe", L"Windows' core" }, { L"smss.exe", L"Windows' core" },
        { L"wininit.exe", L"Windows' core" }, { L"userinit.exe", L"sign-in" }, { L"svchost.exe", L"services" }, { L"dwm.exe", L"draws every program's windows" },
        { L"fontdrvhost.exe", L"fonts of every program" }, { L"conhost.exe", L"console windows have colors of their own" },
        { L"sihost.exe", L"the shell's XAML host" }, { L"shellhost.exe", L"the shell's XAML host" }, { L"applicationframehost.exe", L"Store apps' frames" },
        { L"runtimebroker.exe", L"Store apps" }, { L"wwahost.exe", L"Store apps" }, { L"lockapphost.exe", L"the lock screen" }, { L"backgroundtaskhost.exe", L"Store apps" },
        { L"gamepanel.exe", L"over games" }, { L"ctfmon.exe", L"text input of every program" }, { L"systemsettingsadminflows.exe", L"XAML, dark by itself" },
        { L"openwith.exe", L"XAML, dark by itself" }, { L"pickerhost.exe", L"XAML, dark by itself" }, { L"taskmgr.exe", L"XAML, dark by itself" },
        { L"dllhost.exe", L"runs other programs' components" }, { L"prevhost.exe", L"runs other programs' components" }, { L"msiexec.exe", L"runs other programs' installers" },
        { L"regsvr32.exe", L"runs other programs' components" }, { L"werfault.exe", L"works on a program that crashed, a game included" },
        { L"mshta.exe", L"runs other programs' pages" }, { L"wscript.exe", L"runs scripts" }, { L"cscript.exe", L"runs scripts" },
        { L"powershell.exe", L"runs scripts, their windows included" }, { L"powershell_ise.exe", L"draws by itself (WPF)" },
        { L"taskhostw.exe", L"runs other programs' tasks" }, { L"smartscreen.exe", L"a security question" }, { L"bcastdvr.exe", L"records games" },
        { L"presentationhost.exe", L"runs other programs' pages" },
    };

    inline bool Same(const wchar_t* a, int n, const wchar_t* b) { return CompareStringOrdinal(a, n, b, n, TRUE) == CSTR_EQUAL; }

    /// Whether Windows installed this file: it belongs to TrustedInstaller, which only Windows' own servicing writes as.
    inline bool OwnedByWindows(const wchar_t* path)
    {
        PSID owner = nullptr, installer = nullptr;
        PSECURITY_DESCRIPTOR descriptor = nullptr;
        bool same = false;
        if (GetNamedSecurityInfoW(path, SE_FILE_OBJECT, OWNER_SECURITY_INFORMATION, &owner, nullptr, nullptr, nullptr, &descriptor) == ERROR_SUCCESS && owner
            && ConvertStringSidToSidW(L"S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", &installer))
            same = EqualSid(owner, installer) != FALSE;
        if (installer) LocalFree(installer);
        if (descriptor) LocalFree(descriptor);
        return same;
    }

    /// By the exe's full path; the command line counts only for rundll32 (null: not known, so no).
    inline Target Decide(const wchar_t* exe, const wchar_t* commandLine)
    {
        wchar_t windows[MAX_PATH];
        const int n = static_cast<int>(GetSystemWindowsDirectoryW(windows, MAX_PATH)), length = exe ? lstrlenW(exe) : 0;
        if (n <= 0 || n >= MAX_PATH || length <= n + 1 || length >= MAX_PATH || exe[n] != L'\\' || !Same(exe, n, windows)) return None;
        // Folders of XAML hosts (search, Start, the shell experience, text input, Settings), of 32-bit programs (the DLL is 64-bit) and
        // of .NET's hosts of other programs' code.
        for (const auto folder : { L"\\SystemApps\\", L"\\ImmersiveControlPanel\\", L"\\SysWOW64\\", L"\\Microsoft.NET\\" })
            if (const int f = lstrlenW(folder); length > n + f && Same(exe + n, f, folder)) return None;
        const wchar_t* name = exe + length;
        while (name[-1] != L'\\') name--;
        const int size = lstrlenW(name);
        for (const auto& never : Excluded)
            if (lstrlenW(never.name) == size && Same(name, size, never.name)) return None;
        if (!OwnedByWindows(exe)) return None;
        if (size == 12 && Same(name, 12, L"explorer.exe")) return ExplorerDialogs;
        if (size == 12 && Same(name, 12, L"rundll32.exe"))
        {
            // Its first argument, right after the program's name: shell32.dll (alone, or with System32's path) and Control_RunDLL.
            const wchar_t* at = commandLine ? commandLine : L"";
            if (*at == L'"') { do at++; while (*at && *at != L'"'); if (*at) at++; }
            else while (*at && *at != L' ' && *at != L'\t') at++;
            while (*at == L' ' || *at == L'\t') at++;
            if (*at == L'"') at++;
            wchar_t system[MAX_PATH]; // a full path only when it is System32's
            const int m = static_cast<int>(GetSystemDirectoryW(system, MAX_PATH));
            const wchar_t* dll = m > 0 && m < MAX_PATH && lstrlenW(at) > m && Same(at, m, system) && at[m] == L'\\' ? at + m + 1 : at;
            constexpr wchar_t applet[] = L"shell32.dll,Control_RunDLL";
            constexpr int part = _countof(applet) - 1;
            if (lstrlenW(dll) >= part && Same(dll, part, applet)) return Program;
            return None;
        }
        return Program;
    }

    /// This process runs as SYSTEM: never dark, whatever its exe.
    inline bool IsSystem()
    {
        HANDLE token = nullptr;
        BYTE buffer[256];
        DWORD bytes = 0;
        if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &token)) return true;
        const bool read = GetTokenInformation(token, TokenUser, buffer, sizeof buffer, &bytes) != FALSE;
        CloseHandle(token);
        return !read || IsWellKnownSid(reinterpret_cast<TOKEN_USER*>(buffer)->User.Sid, WinLocalSystemSid);
    }
}
