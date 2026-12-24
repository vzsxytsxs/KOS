// Steam's in-game overlay switch (phase 26f): the one value EnableGameOverlay in the signed-in account's localconfig.vdf,
// changed only when the user asks for it, and only with Steam closed (it writes the file as it exits). A header alone:
// KosCouch.exe and the test library build it. What reaches Windows and Steam is given by the caller (Steam below).
#pragma once
#include <windows.h>
#include <algorithm>
#include <cwctype>
#include <functional>
#include <optional>
#include <string>
#include <vector>

namespace KosCouch
{
    /// Where the switch is in a localconfig.vdf: the byte after the "{" of UserLocalConfigStore/system, and the key's value
    /// (Value npos: the key isn't there, which is Steam's default, on).
    struct OverlayAt { size_t Block = 0, Value = std::string::npos, Length = 0; };

    /// Nothing when the file isn't as Steam writes it (quoted names and values, braces, // comments), when it hasn't exactly one
    /// such block, or has the key twice in it: nothing is then written.
    inline std::optional<OverlayAt> FindOverlay(const std::string& file)
    {
        std::vector<std::string> path;
        std::optional<std::string> name;
        OverlayAt at;
        int blocks = 0, keys = 0;
        const auto inSystem = [&] { return path.size() == 2 && _stricmp(path[0].c_str(), "UserLocalConfigStore") == 0 && _stricmp(path[1].c_str(), "system") == 0; };
        for (size_t i = 0; i < file.size();)
        {
            const char c = file[i];
            if (c == ' ' || c == '\t' || c == '\r' || c == '\n') { i++; continue; }
            if (c == '/' && i + 1 < file.size() && file[i + 1] == '/')
            {
                i = file.find('\n', i);
                if (i == std::string::npos) break;
                continue;
            }
            if (c == '{')
            {
                if (!name) return std::nullopt;
                path.push_back(*name);
                name.reset();
                i++;
                if (inSystem()) { blocks++; at.Block = i; }
                continue;
            }
            if (c == '}')
            {
                if (name || path.empty()) return std::nullopt;
                path.pop_back();
                i++;
                continue;
            }
            if (c != '"') return std::nullopt;
            size_t end = i + 1;
            while (end < file.size() && file[end] != '"') end += file[end] == '\\' ? 2 : 1;
            if (end >= file.size()) return std::nullopt;
            const auto text = file.substr(i + 1, end - i - 1);
            if (!name) name = text;
            else
            {
                if (inSystem() && _stricmp(name->c_str(), "EnableGameOverlay") == 0) { keys++; at.Value = i + 1; at.Length = text.size(); }
                name.reset();
            }
            i = end + 1;
        }
        if (name || !path.empty() || blocks != 1 || keys > 1) return std::nullopt;
        return at;
    }

    /// 1 on, 0 off, -2 the file isn't one this can read.
    inline int OverlayIn(const std::string& file)
    {
        const auto at = FindOverlay(file);
        if (!at) return -2;
        return at->Value != std::string::npos && file.compare(at->Value, at->Length, "0") == 0 ? 0 : 1;
    }

    /// The file with the switch on or off, every other byte as it was.
    inline std::optional<std::string> WithOverlay(const std::string& file, bool on)
    {
        const auto at = FindOverlay(file);
        if (!at) return std::nullopt;
        std::string out = file;
        if (at->Value != std::string::npos) out.replace(at->Value, at->Length, on ? "1" : "0");
        else if (!on) out.insert(at->Block, std::string(file.find("\r\n") != std::string::npos ? "\r\n" : "\n") + "\t\t\"EnableGameOverlay\"\t\t\"0\"");
        return out;
    }

    inline std::optional<std::string> ReadBytes(const std::wstring& path)
    {
        const HANDLE file = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, 0, nullptr);
        if (file == INVALID_HANDLE_VALUE) return std::nullopt;
        std::optional<std::string> bytes;
        LARGE_INTEGER size{};
        DWORD read = 0;
        if (GetFileSizeEx(file, &size) && size.QuadPart <= 16 * 1024 * 1024)
        {
            std::string all(static_cast<size_t>(size.QuadPart), '\0');
            if (ReadFile(file, all.data(), static_cast<DWORD>(all.size()), &read, nullptr) && read == all.size()) bytes = std::move(all);
        }
        CloseHandle(file);
        return bytes;
    }

    /// Writes the switch: the file as it was before this change is copied to "file.kos-backup", the new one is written beside
    /// it, moved over it and read back. Both names are made anew (what was at them, a link too, goes). False leaves the file as
    /// it was; a new one that reads back wrong is replaced by the copy, and should that fail too the copy stays beside it.
    inline bool WriteOverlay(const std::wstring& path, bool on)
    {
        const auto before = ReadBytes(path);
        if (!before) return false;
        const auto after = WithOverlay(*before, on);
        if (!after) return false;
        if (*after == *before) return true;
        const auto backup = path + L".kos-backup", temp = path + L".kos-new";
        DeleteFileW(backup.c_str());
        DeleteFileW(temp.c_str());
        if (!CopyFileW(path.c_str(), backup.c_str(), TRUE)) return false;
        const HANDLE file = CreateFileW(temp.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_NEW, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (file == INVALID_HANDLE_VALUE) return false;
        DWORD written = 0;
        const bool whole = WriteFile(file, after->data(), static_cast<DWORD>(after->size()), &written, nullptr) && written == after->size() && FlushFileBuffers(file);
        CloseHandle(file);
        if (!whole || !MoveFileExW(temp.c_str(), path.c_str(), MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH))
        {
            DeleteFileW(temp.c_str());
            return false;
        }
        if (ReadBytes(path) == after) return true;
        CopyFileW(backup.c_str(), path.c_str(), FALSE);
        return false;
    }

    /// Steam's folder as its registry value holds it (with slashes), when it is a full path on a drive of this PC; empty for
    /// anything else (a relative or a network path: nothing there is read or run).
    inline std::wstring SteamFolder(std::wstring path)
    {
        std::replace(path.begin(), path.end(), L'/', L'\\');
        if (path.size() < 3 || !iswalpha(path[0]) || path[1] != L':' || path[2] != L'\\' || GetDriveTypeW(path.substr(0, 3).c_str()) == DRIVE_REMOTE) return {};
        return path;
    }

    /// The settings file of the account in use, under Steam's folder: the account Steam names (user), and when it names none
    /// (0: seen on a PC with Steam open and signed in) the one whose file was written last. Empty when there is none.
    inline std::wstring SettingsFile(const std::wstring& steam, unsigned long user)
    {
        const auto of = [&](const std::wstring& account) { return steam + L"\\userdata\\" + account + L"\\config\\localconfig.vdf"; };
        if (user) return of(std::to_wstring(user));
        WIN32_FIND_DATAW found;
        const HANDLE search = FindFirstFileW((steam + L"\\userdata\\*").c_str(), &found);
        if (search == INVALID_HANDLE_VALUE) return {};
        std::wstring newest;
        FILETIME written{};
        do
        {
            const std::wstring account = found.cFileName;
            WIN32_FILE_ATTRIBUTE_DATA file{};
            if (account == L"0" || account.find_first_not_of(L"0123456789") != std::wstring::npos
                || !GetFileAttributesExW(of(account).c_str(), GetFileExInfoStandard, &file) || CompareFileTime(&file.ftLastWriteTime, &written) <= 0) continue;
            written = file.ftLastWriteTime;
            newest = of(account);
        } while (FindNextFileW(search, &found));
        FindClose(search);
        return newest;
    }

    /// What the switch asks of Windows and Steam: the window gives the real ones, the tests their own. File: the settings file
    /// of the account in use, empty unless Steam is open. Close: asks Steam to exit, true once it has. Start: opens Steam again.
    struct Steam
    {
        std::wstring File;
        std::function<bool()> GameRunning, Close, Start;
    };
    enum class OverlayResult { Done, NotOpen, GameRunning, NotClosed, NotWritten, NotReopened };

    /// Steam is closed only for a change that can be made: never with a game open through it, nor for a file this can't read.
    /// It is opened again whether the write worked or not.
    inline OverlayResult SwitchOverlay(const Steam& steam, bool on)
    {
        if (steam.File.empty()) return OverlayResult::NotOpen;
        if (steam.GameRunning()) return OverlayResult::GameRunning;
        const auto text = ReadBytes(steam.File);
        if (!text || !FindOverlay(*text)) return OverlayResult::NotWritten;
        if (!steam.Close()) return OverlayResult::NotClosed;
        const bool written = WriteOverlay(steam.File, on); // read again: Steam wrote the file as it closed
        const bool started = steam.Start();
        return !written ? OverlayResult::NotWritten : started ? OverlayResult::Done : OverlayResult::NotReopened;
    }
}
