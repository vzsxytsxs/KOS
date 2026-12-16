// Saving for KOS Photos and KOS Video: see Save.h for the rules.
#include "Save.h"
#include <windows.h>
#include <random>

namespace KosMedia
{
    namespace
    {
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

        /// Writes and checks the temporary file, then lets place() give it its name. Whatever fails, the temporary file is deleted
        /// and nothing else was touched.
        SaveResult Save(const std::wstring& original, const std::wstring& extension, const Writer& write, const Verifier& verify,
                        const std::function<bool(const std::wstring& temp, SaveResult& result)>& place)
        {
            SaveResult r;
            const std::wstring temp = TempPath(original, extension);
            if (temp.empty()) { r.Error = SaveError::Write; r.Code = ERROR_FILE_EXISTS; return r; }
            const auto fail = [&](SaveError error, unsigned long code)
            {
                DeleteFileW(temp.c_str());
                r.Error = error; r.Code = code; r.Path.clear();
                return r;
            };
            try
            {
                SetLastError(0);
                if (!write(temp)) return fail(SaveError::Write, GetLastError());
                SetLastError(0);
                if (!verify(temp)) return fail(SaveError::Verify, GetLastError());
                if (!place(temp, r)) return fail(SaveError::Move, GetLastError());
            }
            catch (...) { return fail(SaveError::Write, ERROR_OUTOFMEMORY); } // a writer that threw (no memory for the pixels)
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
        return Save(original, extension, write, verify, [&](const std::wstring& temp, SaveResult& r)
        {
            // A rename that doesn't replace: Windows itself refuses a name that exists, so two saves at once can't take the same one.
            for (int attempt = 1; attempt <= 999; attempt++)
            {
                r.Path = CopyName(original, suffix, extension, attempt);
                if (MoveFileExW(temp.c_str(), r.Path.c_str(), MOVEFILE_WRITE_THROUGH)) return true;
                if (GetLastError() != ERROR_ALREADY_EXISTS && GetLastError() != ERROR_FILE_EXISTS) return false;
            }
            return false;
        });
    }

    SaveResult Replace(const std::wstring& original, const Writer& write, const Verifier& verify)
    {
        return Save(original, L"", write, verify, [&](const std::wstring& temp, SaveResult& r)
        {
            r.Path = original;
            // One rename over the original: it is the old file or the new one, never a part of either.
            return MoveFileExW(temp.c_str(), original.c_str(), MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH) != 0;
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

extern "C" int KosMediaSave(const wchar_t* original, const wchar_t* suffix, const wchar_t* extension, int replace, const unsigned char* data, int size, int failAt, wchar_t* out, int outLength)
{
    const KosMedia::Writer write = [&](const std::wstring& path)
    {
        if (failAt != 1) return KosMedia::WriteNew(path, data, static_cast<size_t>(size));
        KosMedia::WriteNew(path, data, static_cast<size_t>(size) / 2); // the disk filled up halfway: half a file is left for Save to clean
        SetLastError(ERROR_DISK_FULL);
        return false;
    };
    const KosMedia::Verifier verify = [&](const std::wstring&) { return failAt != 2; };
    const auto r = replace ? KosMedia::Replace(original, write, verify) : KosMedia::SaveCopy(original, suffix ? suffix : L"", extension ? extension : L"", write, verify);
    if (out && outLength > 0) { *out = 0; CopyOut(r.Path, out, outLength); }
    return static_cast<int>(r.Error);
}

extern "C" int KosMediaExtraStreams(const wchar_t* path) { return KosMedia::HasExtraStreams(path ? path : L"") ? 1 : 0; }
