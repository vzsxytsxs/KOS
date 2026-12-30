#pragma once
// KOS Video's logic without the engine (Media Foundation) or the window: reading an MP4/MOV file's boxes (tracks, duration, key
// frames, where its metadata is), planning a cut (where it really falls) and listing what the metadata cleaner removes.
// KosVideo.exe links it; KosVideoCore.dll (build.cmd) exports the C functions at the end so the xUnit tests call the same code.
//
// The file is untrusted input (it may come from the internet): every size and offset is checked against the bytes that are really
// there before anything is read, the depth and the number of boxes are limited, and a table is never trusted for its own length.
#include <cstdint>
#include <functional>
#include <string>
#include <vector>

namespace KosVideo
{
    /// 100-ns units per second (Media Foundation's time unit).
    constexpr int64_t Hns = 10'000'000;

    // Limits for an untrusted file. Past any of them the file still plays (the engine decides that); it just can't be edited.
    /// Boxes inside boxes.
    constexpr int MaxDepth = 12;
    /// Boxes in the whole file.
    constexpr uint32_t MaxBoxes = 100'000;
    /// The movie box ('moov') is read into memory whole.
    constexpr uint64_t MaxMovieBytes = 256ull << 20;
    constexpr uint32_t MaxTracks = 64;
    /// Samples (frames) in one track: 18 hours at 60 frames a second.
    constexpr uint32_t MaxSamples = 4'000'000;
    /// Samples in all the tracks together (each one is kept in memory while the file is open): a long video and its sound.
    constexpr uint64_t MaxAllSamples = 8'000'000;
    /// Reference boxes in one track's 'tref' (a real file has one or two).
    constexpr size_t MaxReferences = 32;

    /// The file as the core reads it. Read returns false when the range isn't wholly inside the file or the read fails.
    struct Source
    {
        uint64_t Size = 0;
        std::function<bool(uint64_t offset, void* buffer, size_t bytes)> Read;
    };

    /// Why a file can't be edited (or a cut can't be made).
    enum class Problem
    {
        None,
        /// The file couldn't be read.
        Unreadable,
        /// Not an MP4/MOV file.
        NotMp4,
        /// A box says it is longer than the file: the file is cut short.
        Truncated,
        /// A box with an impossible size, or bytes that aren't a box where one must be.
        BadBox,
        TooDeep,
        TooManyBoxes,
        /// Over MaxMovieBytes, MaxTracks or MaxSamples.
        TooBig,
        /// No movie box.
        NoMovie,
        /// A sample table that contradicts itself or says it is longer than it is.
        BadTable,
        /// A track's data is outside the file.
        OutOfFile,
        /// Fragmented MP4 ('moof'): not handled.
        Fragmented,
        /// Compressed or encrypted movie.
        Unsupported,
        /// Cut only: no video track.
        NoVideo,
        /// Cut only: more than one video track (Windows' MP4 writer takes one).
        ManyVideos,
        /// Cut only: a sound format Windows' MP4 writer can't copy.
        SoundFormat,
        /// Cut only: nothing would be left.
        Empty,
        /// Cut only: the part to remove is shorter than the distance between key frames (the exact cut can do it).
        TooShort,
        /// Cleaning only: a kept track's data lies where the cleaner would write (inside unused space, a 'uuid' box, the movie's
        /// user data...). Removing the metadata would damage the video or the sound, so nothing is removed.
        Overlap,
    };
    const char* Name(Problem p);

    enum class TrackKind
    {
        Video,
        Audio,
        Subtitle,
        /// A text (or picture) track another track names as its chapters. The cleaner removes it.
        Chapter,
        /// Anything else: timed metadata (GPS on phones and action cameras), time code, hints. The cleaner removes it.
        Data,
    };

    struct Range { uint64_t Offset = 0, Size = 0; };

    struct Track
    {
        uint32_t Id = 0;
        TrackKind Kind = TrackKind::Data;
        /// Four-character codes: the handler ('vide', 'soun'...) and the first sample description's format ('avc1', 'mp4a'...).
        uint32_t Handler = 0, Codec = 0;
        /// Ticks per second, and the length in ticks (the sum of the sample durations).
        uint32_t Timescale = 0;
        uint64_t Duration = 0;
        uint32_t Width = 0, Height = 0;
        uint32_t SampleRate = 0, Channels = 0;
        uint32_t Samples = 0, Keys = 0;
        /// Frames are stored in another order than they are shown (B-frames).
        bool Reordered = false;
        /// Where the track's data is in the file, one range per chunk.
        std::vector<Range> Chunks;
        /// Subtitle tracks only: where each sample is (with Pts and Durations, the player reads the lines from them), and the
        /// media's language as 'mdhd' packs it (three letters of five bits).
        std::vector<Range> SampleRanges;
        uint16_t Language = 0;
        // Video tracks only, one entry per sample in the stored (decode) order: when it is shown and for how long, in ticks, and
        // whether decoding can start at it. The times are the media's own: edit lists are not applied, as Windows' MP4 reader doesn't.
        std::vector<int64_t> Pts;
        std::vector<uint32_t> Durations;
        std::vector<uint8_t> Key;
        /// The first sample (for the marks an encoder leaves inside the video) and the size of a NAL length field (0 = not H.264/HEVC).
        Range FirstSample;
        uint8_t NalLength = 0;
    };

    /// What a piece of metadata is, for the information panel.
    enum class Mark
    {
        Title, Author, Comment, Location, Make, Model, Software, Date, Cover, Chapters, Xmp,
        /// Creation and modification times in the movie, track and media headers.
        Dates,
        /// Track and handler names.
        Names,
        /// The encoder's name and vendor in a sample description.
        Encoder,
        /// A track that isn't video, sound or subtitle (see TrackKind::Data).
        DataTrack,
        /// Bytes in unused space ('free', 'skip').
        Leftover,
        Other,
        /// Text an encoder wrote inside the compressed video (SEI user data). Not container metadata: removing it would mean
        /// changing the video's own bytes, so it is reported and never claimed as removed.
        InVideo,
    };
    const char* Name(Mark m);

    struct Finding
    {
        Mark Kind = Mark::Other;
        /// The box or key it was found in ("©nam", "com.apple.quicktime.make"...), printable.
        std::string Name;
        /// A short printable preview (UTF-8), empty when there is none.
        std::string Value;
        /// False when the cleaner leaves it: it is then never reported as removed.
        bool Removable = true;
    };

    /// One change the cleaner makes to a copy of the file. Nothing moves: the file keeps its size and every offset.
    /// Header 0: zero the bytes [Offset, Offset + Size). Header 8 or 16: the box at Offset (Size bytes, with a header that long)
    /// becomes unused space: its type becomes 'free' and its content zeros.
    struct Patch { uint64_t Offset = 0, Size = 0; uint32_t Header = 0; };

    struct Movie
    {
        /// Not None: the file can't be edited (Tracks, Findings and Patches are then empty).
        Problem Error = Problem::None;
        /// Not None: metadata can be removed but the file can't be cut (or have its sound removed).
        Problem CutError = Problem::None;
        /// Not None: the metadata can't be removed safely (Patches is then empty and no finding is removable).
        Problem CleanError = Problem::None;
        /// The major brand ('isom', 'qt  '...), 0 when the file has no 'ftyp'.
        uint32_t Brand = 0;
        /// From the movie header, in Hns.
        int64_t Duration = 0;
        std::vector<Track> Tracks;
        /// Index in Tracks of the video track cuts are planned on, -1 when there is none.
        int Video = -1;
        std::vector<Finding> Findings;
        /// Empty: the cleaner has nothing to do (what a cleaned file must read back as).
        std::vector<Patch> Patches;
    };

    Movie Inspect(const Source& file);

    /// A file opened for reading. handle is INVALID_HANDLE_VALUE (and Size 0) when it couldn't be opened; close it with CloseHandle.
    Source OpenFile(const wchar_t* path, void*& handle);
    /// Inspect on the file at a path. Problem::Unreadable when it can't be opened.
    Movie InspectPath(const wchar_t* path);

    /// Ticks to Hns, rounded down.
    int64_t ToHns(int64_t ticks, uint32_t timescale);

    /// A part of the video that is kept. Times are Hns in the media's timeline (what the engine's samples carry).
    struct Cut
    {
        Problem Error = Problem::None;
        /// The first frame shown and the end of the last one: where the cut really falls.
        int64_t Start = 0, End = 0;
        uint32_t Frames = 0;
        /// Fast cut: the samples kept, [First, Until) in stored order (frames of an earlier group stored after First are dropped).
        uint32_t First = 0, Until = 0;
        /// Exact cut: the key frame decoding starts at.
        int64_t DecodeFrom = 0;
    };

    /// Keep [from, to). Fast (no re-encoding): it starts at the key frame nearest to `from` and ends at the nearest point after
    /// which no kept frame needs a dropped one. Exact (re-encoding): the nearest frames.
    Cut PlanKeep(const Track& video, int64_t from, int64_t to, bool exact);

    struct Removal
    {
        Problem Error = Problem::None;
        /// What is kept before and after the removed part; either may have no frames (the part touches an end).
        Cut Before, After;
        /// The length of the result.
        int64_t Duration = 0;
    };

    /// Remove [from, to) and join what is left.
    Removal PlanRemove(const Track& video, int64_t from, int64_t to, bool exact);

    /// Every frame's time in Hns, in the order the frames are shown.
    std::vector<int64_t> FrameTimes(const Track& video);
    /// One frame back: where to seek, exactly, to show the frame before the one shown at `now`. As late inside that frame as
    /// leaves `least` between it and now, because the player ignores a shorter seek (frames shorter than `least` are skipped).
    /// -1: there is no frame before.
    int64_t StepBack(const std::vector<int64_t>& frames, int64_t now, int64_t least);

    /// The metadata cleaner's writer: `to`, which must not exist, becomes `from` with the patches of its inspection (returned in
    /// `before`) applied. The same size and offsets, one data stream. False: nothing is left at `to`, and GetLastError says why
    /// (ERROR_INVALID_DATA: the file can't be edited or cleaned, see before.Error and before.CleanError).
    bool WriteClean(const wchar_t* from, const wchar_t* to, Movie& before);
    /// The same patches written into the file itself. Only for a file the app has just written (what Windows' MP4 writer stamps
    /// on it: its dates, its version, an encoder name): never for the user's file, which is cleaned on a copy. False: the file
    /// may be half patched and must be deleted.
    bool CleanInPlace(const wchar_t* path, Movie& before);
    /// The read-back after WriteClean: the file opens, has nothing left that can be removed, and its video, sound and subtitle
    /// tracks are the ones `before` had, where they were. False: the copy must not be kept.
    bool IsClean(const Movie& before, const wchar_t* path);

    /// Whether a name given to the app is a file it opens: not an address ("http://", "file://"), not a device (a name that
    /// starts with two backslashes, a dot and a backslash), and no colon but the drive's ("C:", also after the long-path prefix):
    /// "a.mp4:name" is an alternate data stream of a.mp4, and a copy written beside it would be one too.
    bool IsFilePath(const std::wstring& path);
}

// The test exports live in KosVideoCore.dll only (shell\build.cmd defines KOS_VIDEO_EXPORTS on its line): KosVideo.exe exports nothing.
#ifdef KOS_VIDEO_EXPORTS
// For the tests (KosVideoCore.dll). Strings are UTF-16; a function writing text returns its length, or -1 when out is too small.
extern "C"
{
    /// Lines: "ok" or "error=<problem>", then brand=, duration=, cut=, video=, clean=, track=..., finding=<kind>|<name>|<value>|<removable>, patch=<offset>,<size>,<header>.
    __declspec(dllexport) int KosVideoInspect(const wchar_t* path, wchar_t* out, int outLength);
    __declspec(dllexport) int KosVideoPlanKeep(const wchar_t* path, int64_t from, int64_t to, int exact, wchar_t* out, int outLength);
    __declspec(dllexport) int KosVideoPlanRemove(const wchar_t* path, int64_t from, int64_t to, int exact, wchar_t* out, int outLength);
    /// WriteClean then IsClean: "ok", "error=write;code=<Windows error>" or "error=verify" (the copy is then left for the test to look at).
    __declspec(dllexport) int KosVideoClean(const wchar_t* from, const wchar_t* to, wchar_t* out, int outLength);
    /// IsClean(what `before` inspects as, path): 1 or 0.
    __declspec(dllexport) int KosVideoIsClean(const wchar_t* before, const wchar_t* path);
    /// StepBack on the file's video track: where to seek (-1: no frame before, -2: the file can't be read), and in `frame` the
    /// time of the frame that seek shows.
    __declspec(dllexport) int64_t KosVideoStepBack(const wchar_t* path, int64_t now, int64_t least, int64_t* frame);
    /// CleanInPlace: 1 or 0.
    __declspec(dllexport) int KosVideoCleanInPlace(const wchar_t* path);
    /// IsFilePath: 1 or 0.
    __declspec(dllexport) int KosVideoIsFilePath(const wchar_t* path);
}
#endif
