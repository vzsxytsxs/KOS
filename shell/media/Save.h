#pragma once
// How KOS Photos and KOS Video save (shell\media: the code the two apps share; KosMediaCore.dll, and only it, exports the C functions
// below so the xUnit tests can call it: they are behind KOS_MEDIA_EXPORTS, which shell\build.cmd defines on the DLL's line alone). The
// rules, the same for both:
//  - The main button writes a copy beside the original, "name (suffix).ext", then "name (suffix 2).ext"...: never over a file that exists.
//  - The second button replaces the original: the new file is written under a temporary name in the same folder, checked (it opens),
//    and only then renamed over the original. A failure at any point leaves the original as it was, whole, and no temporary file.
//  - What is written is always a new file, so it has no alternate data streams (Zone.Identifier says where a file was downloaded from).
//    The replace is a rename over the original, never ReplaceFileW, which would carry the original's streams onto the new file.
//  - No junction in the original's folder path is followed once the save has begun (with UAC off the apps run as an administrator, and the folder may be one another
//    account can change). The original's folder is opened once, through the path as given, and held open: then it can't be deleted
//    or renamed, nor can a folder above it. Everything happens where that folder really is (its path from the handle, with the
//    volume's own name, so a folder where another volume is mounted is never on the way). A file of the save's own (".guard",
//    hidden, deleted when the save ends) stays open in it, because a folder with a file in it can't be made a junction and an empty
//    one can, even while held. The writer gets the real paths; the temporary file is renamed by its handle relative to the folder's
//    handle, and deleted by its handle.
#include <string>
#include <functional>

namespace KosMedia
{
    enum class SaveError { None = 0, Write = 1, Verify = 2, Move = 3 };

    struct SaveResult
    {
        SaveError Error = SaveError::None;
        unsigned long Code = 0; // Windows' error for Write and Move (0 when the writer or the check didn't say)
        std::wstring Path;      // the file that was written (the copy's name, or the original's)
        bool Ok() const { return Error == SaveError::None; }
    };

    /// Writes the new file at path, which doesn't exist yet (a photo: WriteNew; a video: its own writer). original: where the
    /// original really is, the path to read it by when the writer reads it again. False: it failed, and GetLastError says why when
    /// Windows did.
    using Writer = std::function<bool(const std::wstring& path, const std::wstring& original)>;
    /// Opens what the writer wrote, the way the app opens any file. False: it doesn't open, so it never becomes the copy or the original.
    using Verifier = std::function<bool(const std::wstring& path)>;

    /// The copy's path: "C:\a\photo.jpg", "edited", ".png", 1 -> "C:\a\photo (edited).png"; attempt 2 -> "photo (edited 2).png".
    /// An empty extension keeps the original's.
    std::wstring CopyName(const std::wstring& original, const std::wstring& suffix, const std::wstring& extension, int attempt);

    /// Writes bytes to a file that must not exist (it fails when it does), flushed to the disk before it returns.
    bool WriteNew(const std::wstring& path, const void* data, size_t size);

    /// The main button: a copy beside the original, with the first free name of CopyName. The result's path is in the folder as
    /// the app gave it (the files are where that folder really was when the save began).
    SaveResult SaveCopy(const std::wstring& original, const std::wstring& suffix, const std::wstring& extension, const Writer& write, const Verifier& verify);
    /// The second button: the original replaced by what the writer writes.
    SaveResult Replace(const std::wstring& original, const Writer& write, const Verifier& verify);

    /// Whether a file has any NTFS stream besides its data (the apps' read-back after a save: a saved file must have none).
    /// True also when the streams can't be listed on a volume that has them: unknown is never reported as clean.
    bool HasExtraStreams(const std::wstring& path);
}

#ifdef KOS_MEDIA_EXPORTS
extern "C"
{
    __declspec(dllexport) int KosMediaCopyName(const wchar_t* original, const wchar_t* suffix, const wchar_t* extension, int attempt, wchar_t* out, int outLength);
    /// Test only: a save whose writer writes the bytes (failAt 1: it writes half of them and fails; 2: the check says the file doesn't
    /// open). hook, when not null, is where a test changes the folders as another account could: stage 0 once the folder is open
    /// (path: the original where it really is), 1 when the writer has written (path: the temporary file), 2 right after (path: the
    /// original as the writer got it). Returns the SaveError; out takes the saved path.
    __declspec(dllexport) int KosMediaSave(const wchar_t* original, const wchar_t* suffix, const wchar_t* extension, int replace, const unsigned char* data, int size, int failAt,
                                           void (__stdcall* hook)(int stage, const wchar_t* path), wchar_t* out, int outLength);
    __declspec(dllexport) int KosMediaExtraStreams(const wchar_t* path);
}
#endif
