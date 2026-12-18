// "Open without administrator rights" for KOS Photos and KOS Video: see Token.h for what it is and what it is not.
// The token is made the way KOS Engine makes one to start a program as a standard user (UserLaunch.Unelevated, C#), from this
// process's own token instead of Explorer's.
#include "Token.h"
#include <sddl.h>
#include <string>
#include <vector>

namespace KosMedia
{
    namespace
    {
        const wchar_t* const SettingKey = L"Software\\TheKOS\\Media";
        const wchar_t* const SettingName = L"OpenWithoutAdmin";
        /// Set in the second process's environment: it never starts a third (whatever its token turns out to be).
        const wchar_t* const Marker = L"KOS_MEDIA_WITHOUT_ADMIN";

        struct Handle
        {
            HANDLE H = nullptr;
            ~Handle() { if (H) CloseHandle(H); }
        };
        struct Local
        {
            void* P = nullptr;
            ~Local() { if (P) LocalFree(P); }
        };

        bool Setting(const wchar_t* key)
        {
            DWORD value = 0, size = sizeof value;
            return RegGetValueW(HKEY_CURRENT_USER, key, SettingName, RRF_RT_REG_DWORD, nullptr, &value, &size) == ERROR_SUCCESS && value == 1;
        }

        bool SetSetting(const wchar_t* key, bool on)
        {
            const DWORD value = on ? 1 : 0;
            return RegSetKeyValueW(HKEY_CURRENT_USER, key, SettingName, REG_DWORD, &value, sizeof value) == ERROR_SUCCESS;
        }

        /// A token's variable-size information (its groups, its user, its privileges); empty when it can't be read.
        std::vector<BYTE> Information(HANDLE token, TOKEN_INFORMATION_CLASS what)
        {
            DWORD size = 0;
            GetTokenInformation(token, what, nullptr, 0, &size);
            std::vector<BYTE> buffer(size);
            if (size == 0 || !GetTokenInformation(token, what, buffer.data(), size, &size)) buffer.clear();
            return buffer;
        }

        /// The groups UAC's own filter turns off for a standard user: Administrators, Power Users, the built-in operator groups, and
        /// on a domain Domain, Schema and Enterprise Admins and Group Policy Creator Owners (UserLaunch.IsAdminGroup).
        bool IsAdminGroup(PSID sid)
        {
            if (!IsValidSid(sid)) return false;
            const SID_IDENTIFIER_AUTHORITY* authority = GetSidIdentifierAuthority(sid);
            const UCHAR count = *GetSidSubAuthorityCount(sid);
            if (authority->Value[5] != 5 || count < 2) return false; // not NT AUTHORITY
            const DWORD first = *GetSidSubAuthority(sid, 0), last = *GetSidSubAuthority(sid, count - 1);
            if (first == SECURITY_BUILTIN_DOMAIN_RID && count == 2)
                return last == 544 || last == 547 || last == 548 || last == 549 || last == 550 || last == 551 || last == 556 || last == 569 || last == 579;
            return first == SECURITY_NT_NON_UNIQUE && (last == 512 || last == 518 || last == 519 || last == 520);
        }

        /// The token's owner and default DACL become the user's own: with UAC off they are Administrators', which the new token has
        /// deny-only, so a process started with it couldn't open its own process and thread objects (UserLaunch.OwnDefaults).
        bool OwnDefaults(HANDLE token)
        {
            const std::vector<BYTE> user = Information(token, TokenUser);
            if (user.empty()) return false;
            const PSID sid = reinterpret_cast<const TOKEN_USER*>(user.data())->User.Sid;
            TOKEN_OWNER owner{ sid };
            if (!SetTokenInformation(token, TokenOwner, &owner, sizeof owner)) return false;
            Local text, descriptor;
            if (!ConvertSidToStringSidW(sid, reinterpret_cast<LPWSTR*>(&text.P))) return false;
            const std::wstring sddl = L"D:(A;;GA;;;" + std::wstring(static_cast<const wchar_t*>(text.P)) + L")(A;;GA;;;SY)";
            BOOL present = FALSE, defaulted = FALSE;
            PACL acl = nullptr;
            if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl.c_str(), SDDL_REVISION_1, &descriptor.P, nullptr) ||
                !GetSecurityDescriptorDacl(descriptor.P, &present, &acl, &defaulted) || !present) return false;
            TOKEN_DEFAULT_DACL dacl{ acl };
            return SetTokenInformation(token, TokenDefaultDacl, &dacl, sizeof dacl) != FALSE;
        }

        /// A standard user's copy of this process's token: the administrator groups deny-only, only the privilege every program has
        /// (DISABLE_MAX_PRIVILEGE | LUA_TOKEN), medium integrity. Null with GetLastError when any step fails: never a half-made token.
        HANDLE StandardToken()
        {
            Handle own;
            if (!OpenProcessToken(GetCurrentProcess(), TOKEN_DUPLICATE | TOKEN_QUERY | TOKEN_ASSIGN_PRIMARY | TOKEN_ADJUST_DEFAULT, &own.H)) return nullptr;
            const std::vector<BYTE> groups = Information(own.H, TokenGroups);
            if (groups.empty()) return nullptr;
            const TOKEN_GROUPS* all = reinterpret_cast<const TOKEN_GROUPS*>(groups.data());
            std::vector<SID_AND_ATTRIBUTES> denied;
            for (DWORD i = 0; i < all->GroupCount; i++)
                if (IsAdminGroup(all->Groups[i].Sid)) denied.push_back({ all->Groups[i].Sid, 0 });
            HANDLE made = nullptr;
            if (!CreateRestrictedToken(own.H, DISABLE_MAX_PRIVILEGE | LUA_TOKEN, static_cast<DWORD>(denied.size()), denied.empty() ? nullptr : denied.data(), 0, nullptr, 0, nullptr, &made))
                return nullptr;
            Handle restricted{ made };
            Local medium;
            if (!ConvertStringSidToSidW(L"S-1-16-8192", &medium.P)) return nullptr;
            TOKEN_MANDATORY_LABEL label{};
            label.Label.Sid = medium.P;
            label.Label.Attributes = SE_GROUP_INTEGRITY;
            if (!SetTokenInformation(restricted.H, TokenIntegrityLevel, &label, static_cast<DWORD>(sizeof label) + GetLengthSid(medium.P)) || !OwnDefaults(restricted.H)) return nullptr;
            restricted.H = nullptr;
            return made;
        }

        enum { Stay = 0, Left = 1, Failed = 2 };

        /// LeaveAdmin's decision. Left: started holds the new process's handle. Failed: it should have left and couldn't.
        int Leave(const wchar_t* key, const wchar_t* exe, const wchar_t* commandLine, HANDLE& started)
        {
            started = nullptr;
            if (!Setting(key) || !IsElevated() || GetEnvironmentVariableW(Marker, nullptr, 0) != 0) return Stay;
            SetEnvironmentVariableW(Marker, L"1");
            started = StartWithoutAdmin(exe, commandLine);
            SetEnvironmentVariableW(Marker, nullptr);
            return started ? Left : Failed;
        }
    }

    bool OpenWithoutAdmin() { return Setting(SettingKey); }
    bool SetOpenWithoutAdmin(bool on) { return SetSetting(SettingKey, on); }

    bool IsElevated()
    {
        Handle token;
        TOKEN_ELEVATION elevation{};
        DWORD size = 0;
        return OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &token.H) && GetTokenInformation(token.H, TokenElevation, &elevation, sizeof elevation, &size) && elevation.TokenIsElevated;
    }

    HANDLE StartWithoutAdmin(const wchar_t* exe, const wchar_t* commandLine)
    {
        Handle token{ StandardToken() };
        if (!token.H) return nullptr;
        std::wstring line = commandLine; // CreateProcess may write to it
        STARTUPINFOW startup{ sizeof startup }, own{ sizeof own };
        GetStartupInfoW(&own); // the window opens the way this process was asked to open its own (a shortcut's "maximized")
        startup.dwFlags = own.dwFlags & STARTF_USESHOWWINDOW;
        startup.wShowWindow = own.wShowWindow;
        PROCESS_INFORMATION process{};
        // A restricted copy of this process's own token needs no privilege to be given to a new process.
        if (!CreateProcessAsUserW(token.H, exe, line.data(), nullptr, nullptr, FALSE, 0, nullptr, nullptr, &startup, &process)) return nullptr;
        CloseHandle(process.hThread);
        return process.hProcess;
    }

    void DropPrivileges()
    {
        Handle token;
        if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY | TOKEN_ADJUST_PRIVILEGES, &token.H)) return;
        std::vector<BYTE> buffer = Information(token.H, TokenPrivileges);
        if (buffer.empty()) return;
        TOKEN_PRIVILEGES* privileges = reinterpret_cast<TOKEN_PRIVILEGES*>(buffer.data());
        LUID keep{};
        LookupPrivilegeValueW(nullptr, L"SeChangeNotifyPrivilege", &keep); // the one every program has (walking through folders)
        for (DWORD i = 0; i < privileges->PrivilegeCount; i++)
        {
            const LUID id = privileges->Privileges[i].Luid;
            privileges->Privileges[i].Attributes = id.LowPart == keep.LowPart && id.HighPart == keep.HighPart ? SE_PRIVILEGE_ENABLED : SE_PRIVILEGE_REMOVED;
        }
        AdjustTokenPrivileges(token.H, FALSE, privileges, 0, nullptr, nullptr);
    }

    bool LeaveAdmin()
    {
        wchar_t exe[MAX_PATH * 2] = L"";
        const DWORD length = GetModuleFileNameW(nullptr, exe, ARRAYSIZE(exe));
        if (length == 0 || length >= ARRAYSIZE(exe)) return false;
        HANDLE started = nullptr;
        const int result = Leave(SettingKey, exe, GetCommandLineW(), started);
        if (started) CloseHandle(started);
        if (result == Failed) DropPrivileges(); // it couldn't start again: still fewer rights than it came with, and the file opens
        return result == Left;
    }
}

#ifdef KOS_MEDIA_EXPORTS // the tests' functions: KosMediaCore.dll only (Save.h)
extern "C" int KosMediaLeaveAdmin(const wchar_t* key, const wchar_t* exe, const wchar_t* commandLine, unsigned long* processId)
{
    if (!key || !*key || !exe || !commandLine || !processId) return 0;
    HANDLE started = nullptr;
    const int result = KosMedia::Leave(key, exe, commandLine, started);
    *processId = started ? GetProcessId(started) : 0;
    if (started) CloseHandle(started);
    return result;
}

extern "C" int KosMediaOpenWithoutAdmin(const wchar_t* key, int set)
{
    if (!key || !*key) return 0;
    if (set >= 0 && !KosMedia::SetSetting(key, set == 1)) return -1;
    return KosMedia::Setting(key) ? 1 : 0;
}

extern "C" int KosMediaIsElevated() { return KosMedia::IsElevated() ? 1 : 0; }

extern "C" void CALLBACK KosMediaDropPrivilegesW(HWND, HINSTANCE, LPWSTR, int)
{
    KosMedia::DropPrivileges();
    Sleep(60000);
}
#endif
