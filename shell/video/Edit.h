#pragma once
// KOS Video's editing without the window: cutting a video and removing its sound, written with Windows' Media Foundation as an MP4.
// VideoCore plans (which samples, where the cut really falls); this file reads the samples and writes them. The fast cut copies
// the compressed samples (no re-encoding, so it falls on key frames); the exact cut decodes and encodes again. What Windows' writer
// stamps on the file (its dates, its version, an encoder name) is removed right after, with VideoCore's cleaner.
#include "VideoCore.h"
#include <functional>
#include <string>

namespace KosVideo
{
    struct EditJob
    {
        std::wstring From;
        /// What the two marks mean. None: no cut, the whole video (to remove its sound only).
        enum class Kind { None, Keep, Remove } Cut = Kind::None;
        /// The marks, in Hns: keep [A, B), or remove [A, B) and join what is left.
        int64_t A = 0, B = 0;
        /// Decode and encode again, so the cut falls on the frames asked for. Else nothing is re-encoded and it falls on key frames.
        bool Exact = false;
        bool NoSound = false;
    };

    enum class EditError
    {
        None,
        /// The original can't be read or cut this way: Plan says why.
        Source,
        /// Media Foundation refused a step: Code is its HRESULT.
        Engine,
        /// What was read isn't what the plan expected (the file changed, or Windows reads it differently): nothing is kept.
        Mismatch,
        Canceled,
        /// The pass that removes what Windows' writer stamps on the file failed.
        Clean,
    };

    struct EditResult
    {
        EditError Error = EditError::None;
        Problem Plan = Problem::None;
        long Code = 0;
        /// What the new file must read back as: its video frames, its length (Hns, the kept parts added up) and its sound tracks.
        uint32_t Frames = 0;
        int64_t Duration = 0;
        uint32_t Sound = 0;
    };

    /// Called as the file is written, with 0 to 1. False cancels: the edit stops and nothing is left at `to`.
    using EditProgress = std::function<bool(double done)>;

    /// Writes the job's result at `to`, a path where no file exists. On any error nothing is left there.
    EditResult WriteEdit(const EditJob& job, const wchar_t* to, const EditProgress& progress);

    /// The read-back after WriteEdit, the way the app opens any file: it opens, starts on a key frame, has result.Frames video
    /// frames lasting result.Duration (two frames more or less), result.Sound sound tracks, and nothing the cleaner would remove.
    bool CheckEdit(const EditResult& result, const wchar_t* path);

    const char* Name(EditError e);
}

// The test exports live in KosVideoCore.dll only (shell\build.cmd defines KOS_VIDEO_EXPORTS on its line): KosVideo.exe exports nothing.
#ifdef KOS_VIDEO_EXPORTS
// For the tests (KosVideoCore.dll).
extern "C"
{
    /// WriteEdit then CheckEdit. kind: 0 none, 1 keep, 2 remove. flags: 1 exact, 2 no sound, 4 cancel halfway.
    /// "ok;frames=<n>;duration=<hns>;sound=<n>" or "error=<source|engine|mismatch|canceled|clean|verify>;plan=<problem>;code=<hex>".
    __declspec(dllexport) int KosVideoEdit(const wchar_t* from, const wchar_t* to, int kind, int64_t a, int64_t b, int flags, wchar_t* out, int outLength);
    /// CheckEdit(a result without error that promises these, path): 1 or 0.
    __declspec(dllexport) int KosVideoCheckEdit(const wchar_t* path, uint32_t frames, int64_t duration, uint32_t sound);
    /// The same with a result that reports an error (the writer failed): 1 or 0, whatever the file on disk is.
    __declspec(dllexport) int KosVideoCheckFailedEdit(const wchar_t* path, uint32_t frames, int64_t duration, uint32_t sound);
}
#endif
