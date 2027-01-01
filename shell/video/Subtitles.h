#pragma once
// KOS Video's subtitles: reading a .srt or .vtt file, finding the ones beside a video, and which lines are on screen at a time.
// Nothing here draws or has a window, so the xUnit tests reach it through KosVideoCore.dll. A subtitle file is untrusted input
// (it comes from the internet with the video): everything is bounded, and a broken part is skipped, never an error for the rest.
#include <cstdint>
#include <string>
#include <vector>

namespace KosVideo::Subtitles
{
    /// Past these a file is cut short (cues) or refused (bytes); real files are far below (a long film is ~150 KB, ~2 000 cues).
    constexpr size_t MaxBytes = 8 * 1024 * 1024;
    constexpr size_t MaxCues = 30'000;
    constexpr size_t MaxCueText = 1'000;  // characters of one cue
    constexpr size_t MaxRuns = 64;        // italic and bold stretches of one cue
    constexpr size_t MaxOnScreen = 6;     // cues shown at once (a file whose cues all overlap doesn't fill the screen)
    constexpr size_t MaxFiles = 32;       // files beside one video

    /// Characters [Start, Start + Length) of a text are italic, or bold.
    struct Run
    {
        uint32_t Start = 0, Length = 0;
        bool Italic = false, Bold = false;
    };

    struct Cue
    {
        int64_t From = 0, To = 0; // milliseconds, From < To
        std::wstring Text;        // lines separated by '\n'
        std::vector<Run> Runs;
    };

    /// The cues of a file's bytes, by start time. UTF-8 (with or without BOM), UTF-16 (with BOM, or little endian without), and
    /// otherwise the code page given (0: this Windows'). SRT and WebVTT: the same reader takes both.
    std::vector<Cue> Parse(const std::string& bytes, unsigned codePage = 0);

    /// Text from a file's bytes, the encoding told as Parse does.
    std::wstring Decode(const std::string& bytes, unsigned codePage = 0);

    /// A cue from text with SRT/VTT markup; false when nothing is left to show.
    bool MakeCue(int64_t from, int64_t to, const std::wstring& raw, Cue& cue);

    /// The file's cues; empty when it can't be read, is too big or holds no cue.
    std::vector<Cue> Load(const wchar_t* path, unsigned codePage = 0);

    /// The cues on screen at `ms` with the subtitles `delay` ms late (negative: early), in order: their indexes in `cues`.
    std::vector<size_t> ActiveAt(const std::vector<Cue>& cues, int64_t ms, int64_t delay);

    bool IsSubtitleName(const std::wstring& path);

    struct Found
    {
        std::wstring Path, Tag; // Tag: "pt-BR" of "film.pt-BR.srt", empty for "film.srt"
    };

    /// Of the file names given (a folder's), the subtitles of `video` (a file name): "film.srt", "film.pt-BR.vtt",
    /// "film.en.forced.srt". The best first: Windows' language (`language`, a tag like "pt-BR"; `iso3` its three letters), then
    /// the one without a language, then the others by name.
    std::vector<Found> Match(const std::wstring& video, const std::vector<std::wstring>& names, const std::wstring& language, const std::wstring& iso3);

    /// The same for the files in the video's folder, with this Windows' language; full paths.
    std::vector<Found> Beside(const std::wstring& video);

    /// What a track is called in the menu: its language's own name, or the tag, or (no tag) the file's name.
    std::wstring Label(const Found& file);

    /// The size (0 small, 1 medium, 2 large) and whether the person uses subtitles, remembered in HKCU\<key> (DWORD
    /// VideoSubtitleSize, VideoSubtitles). Absent, of another type or out of range: medium, on.
    struct Choice
    {
        int Size = 1;
        bool On = true;
    };
    Choice ReadChoice(const wchar_t* key);
    bool SaveChoice(const Choice& choice, const wchar_t* key);
}

#ifdef KOS_VIDEO_EXPORTS
extern "C"
{
    /// Test only: Parse (or Load) as a dump, one line per cue: "from-to|text with \n as ¶|italic runs|bold runs" (runs "start+length,").
    __declspec(dllexport) int KosVideoSubtitleParse(const char* bytes, int length, unsigned codePage, wchar_t* out, int outLength);
    __declspec(dllexport) int KosVideoSubtitleLoad(const wchar_t* path, unsigned codePage, wchar_t* out, int outLength);
    /// Test only: ActiveAt over the parsed bytes: "2,3".
    __declspec(dllexport) int KosVideoSubtitleActive(const char* bytes, int length, int64_t ms, int64_t delay, wchar_t* out, int outLength);
    /// Test only: Match over names separated by '\n': one "name|tag" line per match.
    __declspec(dllexport) int KosVideoSubtitleMatch(const wchar_t* video, const wchar_t* names, const wchar_t* language, const wchar_t* iso3, wchar_t* out, int outLength);
    /// Test only: the choice in HKCU\<key>: size + 10 * on (null or empty key: -1); saving returns 1 or 0.
    __declspec(dllexport) int KosVideoReadSubtitleChoice(const wchar_t* key);
    __declspec(dllexport) int KosVideoSaveSubtitleChoice(const wchar_t* key, int size, int on);
}
#endif
