#pragma once
// The subtitle tracks inside a video, read by KOS Video itself (Windows' Media Foundation hands none of them to a player):
// MP4 'tx3g' / QuickTime 'text' through VideoCore's sample tables, and Matroska's (MKV, WebM) SRT, ASS/SSA and WebVTT through
// a small EBML reader. ASS shows as text, without its effects. Picture subtitles (PGS, VobSub) are listed and not shown.
// The file is untrusted: every size is checked against the file, and tracks, cues, block and text sizes are bounded.
#include <functional>
#include "Subtitles.h"

namespace KosVideo::Subtitles
{
    constexpr size_t MaxEmbeddedTracks = 64;
    constexpr size_t MaxBlock = 64 * 1024;             // one line's bytes
    constexpr size_t MaxEmbeddedText = 4'000'000;      // characters, all tracks together
    constexpr size_t MaxEmbeddedCues = 100'000;        // all tracks together (each also under MaxCues)
    constexpr uint64_t MaxSampleBytes = 64 << 20;      // of an MP4's samples read: its table may name the same bytes over and over

    enum class Unusable { No, Picture, Format, Compressed };

    struct Embedded
    {
        uint32_t Number = 0;           // the track's number in the file
        std::wstring Language, Title;  // "por", "pt-BR", "" ; the track's own name
        bool Default = false;
        Unusable Why = Unusable::No;
        std::vector<Cue> Cues;         // by start time
        bool More = false;             // to `progress` only: these follow the ones already given for this track
    };

    /// One batch of `progress` into what was already listed: `more` appends (kept by start time), else the batch is the whole.
    void Merge(std::vector<Cue>& into, std::vector<Cue>&& fresh, bool more);

    /// The tracks in the order they are listed: the language of Windows' (`tag`, as "pt-BR") first, then the file's default ones,
    /// then the others; the file's order within each.
    std::vector<const Embedded*> Order(const std::vector<Embedded>& tracks, const std::wstring& tag);

    /// `progress` gets the tracks with the cues read since it was last called, now and then while a long file is read and once
    /// at the end; false from it stops the reading. The result holds everything.
    /// `every`: milliseconds between calls (the tests give 0: at every element read). Out of memory is thrown, for the caller to say.
    std::vector<Embedded> ReadEmbedded(const wchar_t* path, const std::function<bool(const std::vector<Embedded>&)>& progress = {}, unsigned every = 1000);

    /// "por" or "pt-BR" as the language's own name ("português"); "" when it says nothing.
    std::wstring LanguageName(const std::wstring& code);
}

#ifdef KOS_VIDEO_EXPORTS
extern "C"
{
    /// Test only: ReadEmbedded as a dump: "#number|language|title|default|why" then one "from-to|text|italic|bold" line per cue.
    __declspec(dllexport) int KosVideoSubtitleEmbedded(const wchar_t* path, wchar_t* out, int outLength);
    /// Test only: reading with progress at every element. The number of calls; `stopAfter` above 0 stops at that call;
    /// below 0 the first call throws as out of memory does, and the answer is -3 when that reaches the caller.
    __declspec(dllexport) int KosVideoSubtitleBatches(const wchar_t* path, int stopAfter);
    /// Test only: Order for Windows' language `tag`, as the tracks' numbers "3,2,1".
    __declspec(dllexport) int KosVideoSubtitleOrder(const wchar_t* path, const wchar_t* tag, wchar_t* out, int outLength);
}
#endif
