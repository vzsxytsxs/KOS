// Saving for KOS Photos and KOS Video: see Save.h for the rules.
#include "Save.h"
#include <windows.h>
#include <cstddef>
#include <random>
#include <vector>

// The rename by the folder's handle: Windows' own SetFileInformationByHandle refuses a folder's handle and makes a bare name a
// path under the current folder, so the call underneath it is used.
#pragma comment(lib, "ntdll.lib")
extern "C" NTSYSAPI LONG NTAPI NtSetInformationFile(HANDLE file, void* status, void* information, ULONG length, int informationClass);
extern "C" NTSYSAPI ULONG NTAPI RtlNtStatusToDosError(LONG status);

namespace
{
#ifdef KOS_MEDIA_EXPORTS
    void (__stdcall* g_hook)(int stage, const wchar_t* path) = nullptr; // KosMediaSave's, for the tests (Save.h)
    void Hook(int stage, const std::wstring& path) { if (g_hook) g_hook(stage, path.c_str()); }
#else
    void Hook(int, const std::wstring&) {}
#endif
}

namespace KosMedia
{
    namespace
    {
        struct Handle
        {
            HANDLE H;
            explicit Handle(HANDLE h) : H(h) {}
            Handle(const Handle&) = delete;
            Handle& operator=(const Handle&) = delete;
            ~Handle() { if (Ok()) CloseHandle(H); }
            bool Ok() const { return H != INVALID_HANDLE_VALUE && H != nullptr; }
        };

        /// Where the file name's extension begins (its last dot, unless the name starts with it), else the end of the path.
        size_t ExtensionAt(const std::wstring& path)
        {
            const size_t slash = path.find_last_of(L"\\/");
            const size_t name = slash == std::wstring::npos ? 0 : slash + 1;
            const size_t dot = path.find_last_of(L'.');
            return dot == std::wstring::npos || dot <= name ? path.size() : dot;
        }

        std::wstring ExtensionOr(const std::wstring& original, const std::wstring& extension)
        {
            return extension.empty() ? original.substr(ExtensionAt(original)) : extension;
        }

        std::wstring Join(const std::wstring& folder, const std::wstring& name)
        {
            return folder.empty() || folder.back() == L'\\' ? folder + name : folder + L'\\' + name;
        }

        /// A name in the original's folder that no file has: "photo.kos-1a2b3c4d.tmp.jpg" (the extension stays last: a video's writer
        /// picks its container by it). Empty when eight random names in a row were taken.
        std::wstring TempPath(const std::wstring& original, const std::wstring& extension)
        {
            std::random_device random;
            for (int i = 0; i < 8; i++)
            {
                wchar_t id[16];
                swprintf_s(id, L"%08x", static_cast<unsigned>(random()));
                std::wstring path = original.substr(0, ExtensionAt(original)) + L".kos-" + id + L".tmp" + ExtensionOr(original, extension);
                if (GetFileAttributesW(path.c_str()) == INVALID_FILE_ATTRIBUTES && GetLastError() == ERROR_FILE_NOT_FOUND) return path;
            }
            return {};
        }

        /// Where an open file or folder really is, every junction resolved: "\\?\Volume{...}\a\b" (so a folder where another volume is
        /// mounted is never on the way), or "\\server\share\a\b" on a network share, which has no volume name here. Empty: unknown.
        std::wstring FinalPath(HANDLE h)
        {
            for (const DWORD form : { VOLUME_NAME_GUID, VOLUME_NAME_DOS })
            {
                std::wstring path(MAX_PATH, L'\0');
                DWORD n = GetFinalPathNameByHandleW(h, path.data(), static_cast<DWORD>(path.size()), FILE_NAME_NORMALIZED | form);
                if (n >= path.size())
                {
                    path.resize(n);
                    n = GetFinalPathNameByHandleW(h, path.data(), static_cast<DWORD>(path.size()), FILE_NAME_NORMALIZED | form);
                }
                if (n == 0 || n >= path.size()) continue;
                path.resize(n);
                const std::wstring unc = L"\\\\?\\UNC\\";
                return path.rfind(unc, 0) == 0 ? L"\\" + path.substr(unc.size() - 1) : path;
            }
            return {};
        }

        /// Deletes the file at path itself (a link there, not what it points to), by its handle.
        void DeleteByHandle(const std::wstring& path)
        {
            const Handle file(CreateFileW(path.c_str(), DELETE, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT, nullptr));
            FILE_DISPOSITION_INFO dispose{ TRUE };
            if (file.Ok()) SetFileInformationByHandle(file.H, FileDispositionInfo, &dispose, sizeof dispose);
        }

        /// Gives the open file the name in the folder whose handle this is. False with GetLastError (ERROR_ALREADY_EXISTS: the name is
        /// taken and replace is false).
        bool RenameInFolder(HANDLE file, HANDLE folder, const std::wstring& name, bool replace)
        {
            const ULONG bytes = static_cast<ULONG>(name.size() * sizeof(wchar_t));
            std::vector<unsigned char> buffer(offsetof(FILE_RENAME_INFO, FileName) + bytes + sizeof(wchar_t));
            auto* info = reinterpret_cast<FILE_RENAME_INFO*>(buffer.data());
            info->ReplaceIfExists = replace;
            info->RootDirectory = folder;
            info->FileNameLength = bytes;
            memcpy(info->FileName, name.c_str(), bytes);
            ULONG_PTR status[2] = {};
            const LONG result = NtSetInformationFile(file, status, info, static_cast<ULONG>(buffer.size()), 10 /* FileRenameInformation */);
            if (result < 0) SetLastError(RtlNtStatusToDosError(result));
            return result >= 0;
        }

        /// Gives the checked temporary file (open, by its handle) its name in the folder (by the folder's handle). The name it took
        /// goes in placed. False with GetLastError.
        using Place = std::function<bool(HANDLE file, HANDLE folder, const std::wstring& name, std::wstring& placed)>;

        /// Writes and checks the temporary file, then lets place() give it its name. Whatever fails, the temporary file is deleted
        /// and nothing else was touched.
        SaveResult Save(const std::wstring& original, const std::wstring& extension, const Writer& write, const Verifier& verify, const Place& place)
        {
            SaveResult r;
            const auto failed = [&](SaveError error, unsigned long code)
            {
                r.Error = error; r.Code = code; r.Path.clear();
                return r;
            };
            std::wstring full(GetFullPathNameW(original.c_str(), 0, nullptr, nullptr), L'\0');
            full.resize(GetFullPathNameW(original.c_str(), static_cast<DWORD>(full.size()), full.data(), nullptr));
            const size_t slash = full.find_last_of(L"\\/");
            if (full.empty() || slash == std::wstring::npos) return failed(SaveError::Write, ERROR_INVALID_NAME);
            std::wstring given = full.substr(0, slash);
            if (given.empty() || given.back() == L':') given += L'\\'; // "C:" is the current folder of C:, "C:\" its root
            const std::wstring name = full.substr(slash + 1);

            // The folder, opened once through the path as given, held until the save ends: a folder that is open can't be deleted or
            // renamed, nor can any folder above it. Everything after works where it really is (see Save.h).
            const Handle folder(CreateFileW(given.c_str(), FILE_LIST_DIRECTORY | SYNCHRONIZE, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, nullptr));
            if (!folder.Ok()) return failed(SaveError::Write, GetLastError());
            const std::wstring real = FinalPath(folder.H);
            if (real.empty()) return failed(SaveError::Write, GetLastError());
            const std::wstring realOriginal = Join(real, name);
            Hook(0, realOriginal);

            // The guard: a file of the save's own in the folder, open until the save ends. A folder with a file in it can't be made a
            // junction (an empty one can, even while it is open). It must be where the folder really is: if it isn't, the folder was
            // made a junction in between, and nothing is written.
            const std::wstring guardPath = TempPath(realOriginal, L".guard");
            const Handle guard(guardPath.empty() ? INVALID_HANDLE_VALUE : CreateFileW(guardPath.c_str(), GENERIC_READ | DELETE, 0, nullptr, CREATE_NEW,
                FILE_ATTRIBUTE_HIDDEN | FILE_ATTRIBUTE_TEMPORARY | FILE_FLAG_DELETE_ON_CLOSE | FILE_FLAG_OPEN_REPARSE_POINT, nullptr));
            if (!guard.Ok()) return failed(SaveError::Write, guardPath.empty() ? ERROR_FILE_EXISTS : GetLastError());
            const std::wstring guardIs = FinalPath(guard.H);
            if (CompareStringOrdinal(guardIs.c_str(), -1, guardPath.c_str(), -1, TRUE) != CSTR_EQUAL) return failed(SaveError::Write, ERROR_REPARSE_POINT_ENCOUNTERED);

            const std::wstring temp = TempPath(realOriginal, extension);
            if (temp.empty()) return failed(SaveError::Write, ERROR_FILE_EXISTS);
            const auto fail = [&](SaveError error, unsigned long code)
            {
                DeleteByHandle(temp);
                return failed(error, code);
            };
            try
            {
                SetLastError(0);
                if (!write(temp, realOriginal)) return fail(SaveError::Write, GetLastError());
                SetLastError(0);
                if (!verify(temp)) return fail(SaveError::Verify, GetLastError());
            }
            catch (...) { return fail(SaveError::Write, ERROR_OUTOFMEMORY); } // a writer that threw (no memory for the pixels)

            // By the file's own handle from here: renamed in the folder by the folder's handle, or deleted.
            const Handle file(CreateFileW(temp.c_str(), GENERIC_WRITE | DELETE, 0, nullptr, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT, nullptr));
            if (!file.Ok()) return fail(SaveError::Move, GetLastError());
            std::wstring placed;
            if (!place(file.H, folder.H, name, placed))
            {
                const DWORD error = GetLastError();
                FILE_DISPOSITION_INFO dispose{ TRUE };
                SetFileInformationByHandle(file.H, FileDispositionInfo, &dispose, sizeof dispose);
                return failed(SaveError::Move, error);
            }
            FlushFileBuffers(file.H); // what MOVEFILE_WRITE_THROUGH did: the rename is on the disk before the save says it is done
            r.Path = full.substr(0, slash + 1) + placed; // the folder as the app gave it, for what it shows and opens next
            return r;
        }
    }

    std::wstring CopyName(const std::wstring& original, const std::wstring& suffix, const std::wstring& extension, int attempt)
    {
        return original.substr(0, ExtensionAt(original)) + L" (" + suffix + (attempt > 1 ? L" " + std::to_wstring(attempt) : L"") + L")" + ExtensionOr(original, extension);
    }

    bool WriteNew(const std::wstring& path, const void* data, size_t size)
    {
        const HANDLE file = CreateFileW(path.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_NEW, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (file == INVALID_HANDLE_VALUE) return false;
        bool ok = true;
        const auto* bytes = static_cast<const unsigned char*>(data);
        while (ok && size > 0)
        {
            const DWORD part = size > (64u << 20) ? (64u << 20) : static_cast<DWORD>(size); // WriteFile takes a DWORD
            DWORD written = 0;
            ok = WriteFile(file, bytes, part, &written, nullptr) && written == part;
            bytes += part; size -= part;
        }
        ok = ok && FlushFileBuffers(file);
        const DWORD error = GetLastError();
        CloseHandle(file);
        if (!ok) { DeleteFileW(path.c_str()); SetLastError(error); }
        return ok;
    }

    SaveResult SaveCopy(const std::wstring& original, const std::wstring& suffix, const std::wstring& extension, const Writer& write, const Verifier& verify)
    {
        return Save(original, extension, write, verify, [&](HANDLE file, HANDLE folder, const std::wstring& name, std::wstring& placed)
        {
            // A rename that doesn't replace: Windows itself refuses a name that exists, so two saves at once can't take the same one.
            for (int attempt = 1; attempt <= 999; attempt++)
            {
                placed = CopyName(name, suffix, extension, attempt);
                if (RenameInFolder(file, folder, placed, false)) return true;
                if (GetLastError() != ERROR_ALREADY_EXISTS && GetLastError() != ERROR_FILE_EXISTS) return false;
            }
            return false;
        });
    }

    SaveResult Replace(const std::wstring& original, const Writer& write, const Verifier& verify)
    {
        return Save(original, L"", write, verify, [&](HANDLE file, HANDLE folder, const std::wstring& name, std::wstring& placed)
        {
            placed = name;
            // One rename over the original: it is the old file or the new one, never a part of either.
            return RenameInFolder(file, folder, name, true);
        });
    }

    bool HasExtraStreams(const std::wstring& path)
    {
        WIN32_FIND_STREAM_DATA data;
        const HANDLE find = FindFirstStreamW(path.c_str(), FindStreamInfoStandard, &data, 0);
        if (find == INVALID_HANDLE_VALUE)
        {
            // A volume without named streams (FAT, exFAT) has none to list; anywhere else a failed listing isn't "clean".
            wchar_t root[MAX_PATH + 1];
            DWORD flags = 0;
            return !(GetVolumePathNameW(path.c_str(), root, MAX_PATH + 1) && GetVolumeInformationW(root, nullptr, 0, nullptr, nullptr, &flags, nullptr, 0) && !(flags & FILE_NAMED_STREAMS));
        }
        bool extra = false;
        do { if (wcscmp(data.cStreamName, L"::$DATA") != 0) extra = true; } while (!extra && FindNextStreamW(find, &data));
        FindClose(find);
        return extra;
    }
}

#ifdef KOS_MEDIA_EXPORTS
namespace
{
    int CopyOut(const std::wstring& text, wchar_t* out, int outLength)
    {
        if (!out || outLength <= 0 || text.size() >= static_cast<size_t>(outLength)) return -1;
        wmemcpy(out, text.c_str(), text.size() + 1);
        return static_cast<int>(text.size());
    }
}

extern "C" int KosMediaCopyName(const wchar_t* original, const wchar_t* suffix, const wchar_t* extension, int attempt, wchar_t* out, int outLength)
{
    return CopyOut(KosMedia::CopyName(original ? original : L"", suffix ? suffix : L"", extension ? extension : L"", attempt), out, outLength);
}

extern "C" int KosMediaSave(const wchar_t* original, const wchar_t* suffix, const wchar_t* extension, int replace, const unsigned char* data, int size, int failAt,
                            void (__stdcall* hook)(int stage, const wchar_t* path), wchar_t* out, int outLength)
{
    g_hook = hook;
    const KosMedia::Writer write = [&](const std::wstring& path, const std::wstring& real)
    {
        if (failAt != 1)
        {
            const bool ok = KosMedia::WriteNew(path, data, static_cast<size_t>(size));
            if (ok) { Hook(1, path); Hook(2, real); }
            return ok;
        }
        KosMedia::WriteNew(path, data, static_cast<size_t>(size) / 2); // the disk filled up halfway: half a file is left for Save to clean
        SetLastError(ERROR_DISK_FULL);
        return false;
    };
    const KosMedia::Verifier verify = [&](const std::wstring&) { return failAt != 2; };
    const auto r = replace ? KosMedia::Replace(original, write, verify) : KosMedia::SaveCopy(original, suffix ? suffix : L"", extension ? extension : L"", write, verify);
    g_hook = nullptr;
    if (out && outLength > 0) { *out = 0; CopyOut(r.Path, out, outLength); }
    return static_cast<int>(r.Error);
}

extern "C" int KosMediaExtraStreams(const wchar_t* path) { return KosMedia::HasExtraStreams(path ? path : L"") ? 1 : 0; }
#endif
