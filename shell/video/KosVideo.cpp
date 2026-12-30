// KOS Video (KosVideo.exe): the video player that cuts a video, removes its sound and removes its metadata. One window: Windows'
// Media Engine draws each frame into the window's back buffer (Player.cpp) and Direct2D draws the bars over it. Everything that can
// be decided without a window (an MP4's boxes, where a cut falls, what the cleaner removes: VideoCore; the cut itself: Edit) is in
// its own file, where the xUnit tests reach it. This file is the window: opening (argument, drop, Ctrl+O), the folder's next and
// previous, the keys, the bar that seeks, the cut's marks, the info panel with "remove all metadata", and saving through shell\media.
// It opens files only (never an address), opens no network connection and asks for no elevation. Nothing asks "are you sure?":
// what a button did goes to the notice.
#ifndef UNICODE
#define UNICODE
#define _UNICODE
#endif
#define NOMINMAX
#include <windows.h>
#include <windowsx.h>
#include <shellapi.h>
#include <shlobj.h>
#include <shobjidl.h>
#include <shlwapi.h>
#include <dwmapi.h>
#include <commctrl.h>
#include <d3d11.h>
#include <dxgi1_2.h>
#include <d2d1_1.h>
#include <d2d1helper.h>
#include <dwrite.h>
#include <mferror.h>
#include <winrt/base.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdarg>
#include <cwchar>
#include <memory>
#include <new>
#include <string>
#include <thread>
#include <vector>
#include "VideoCore.h"
#include "Edit.h"
#include "Embedded.h"
#include "Player.h"
#include "Register.h"
#include "Subtitles.h"
#include "Text.h"
#include "..\media\Save.h"
#include "..\media\Theme.h"
#include "..\media\Toast.h"
#include "..\media\Token.h"

namespace
{
    using winrt::com_ptr;
    using namespace KosVideo;
    namespace T = KosVideo::Text;
    namespace Theme = KosMedia::Theme;
    namespace Subs = KosVideo::Subtitles;

    constexpr UINT WM_APP_PLAYER = WM_APP + 1, WM_APP_MOVIE = WM_APP + 2, WM_APP_TICK = WM_APP + 3, WM_APP_SAVED = WM_APP + 4, WM_APP_SUBTITLES = WM_APP + 5;
    constexpr UINT_PTR TimerToast = 1, TimerTip = 2, TimerBurst = 3, TimerHide = 4, TimerProgress = 5, TimerClock = 6;

    // ---------- small things ----------

    std::wstring Fmt(const wchar_t* format, ...)
    {
        wchar_t text[1024];
        va_list args;
        va_start(args, format);
        _vsnwprintf_s(text, _TRUNCATE, format, args);
        va_end(args);
        return text;
    }

    std::wstring NameOf(const std::wstring& path)
    {
        const size_t slash = path.find_last_of(L"\\/");
        return slash == std::wstring::npos ? path : path.substr(slash + 1);
    }

    std::wstring FolderOf(const std::wstring& path)
    {
        const size_t slash = path.find_last_of(L"\\/");
        return slash == std::wstring::npos ? L"" : path.substr(0, slash);
    }

    std::wstring ExtensionOf(const std::wstring& path)
    {
        const std::wstring name = NameOf(path);
        const size_t dot = name.find_last_of(L'.');
        return dot == std::wstring::npos || dot == 0 ? L"" : name.substr(dot);
    }

    bool SamePath(const std::wstring& a, const std::wstring& b) { return CompareStringOrdinal(a.c_str(), -1, b.c_str(), -1, TRUE) == CSTR_EQUAL; }

    std::wstring Wide(const std::string& utf8)
    {
        const int length = MultiByteToWideChar(CP_UTF8, 0, utf8.data(), static_cast<int>(utf8.size()), nullptr, 0);
        std::wstring text(static_cast<size_t>((std::max)(0, length)), L'\0');
        if (length > 0) MultiByteToWideChar(CP_UTF8, 0, utf8.data(), static_cast<int>(utf8.size()), text.data(), length);
        return text;
    }

    /// A four-character code ('avc1') as text.
    std::wstring Code(uint32_t code)
    {
        std::wstring text;
        for (int shift = 24; shift >= 0; shift -= 8) { const auto c = static_cast<wchar_t>((code >> shift) & 0xFF); text += c > 0x20 && c < 0x7F ? c : L'?'; }
        return text;
    }

    /// 1:05 or 1:02:03, with the thousandths where a cut is described.
    std::wstring Clock(double seconds, bool thousandths = false)
    {
        if (!(seconds >= 0)) seconds = 0;
        // without thousandths, 1 ms more: a length one tick short of a whole second (9.99998 s) reads as that second
        const auto total = static_cast<long long>(seconds * 1000 + (thousandths ? 0.5 : 1));
        const long long h = total / 3'600'000, m = total / 60'000 % 60, s = total / 1000 % 60, ms = total % 1000;
        wchar_t text[48];
        if (h) swprintf_s(text, thousandths ? L"%lld:%02lld:%02lld.%03lld" : L"%lld:%02lld:%02lld", h, m, s, ms);
        else swprintf_s(text, thousandths ? L"%lld:%02lld.%03lld" : L"%lld:%02lld", m, s, ms);
        return text;
    }
    std::wstring ClockHns(int64_t hns) { return Clock(static_cast<double>(hns) / Hns, true); }

    std::wstring Bytes(uint64_t bytes)
    {
        if (bytes < 1024) return Fmt(L"%llu B", bytes);
        if (bytes < 1024 * 1024) return Fmt(L"%.1f KB", bytes / 1024.0);
        if (bytes < 1024ull * 1024 * 1024) return Fmt(L"%.1f MB", bytes / (1024.0 * 1024));
        return Fmt(L"%.2f GB", bytes / (1024.0 * 1024 * 1024));
    }

    /// KOS's language (UiLanguage): HKCU\Software\TheKOS, Language exactly "pt-BR" is Portuguese; absent, unreadable or anything else
    /// is English (never Windows' language).
    void ReadLanguage()
    {
        wchar_t v[8] = L"";
        DWORD size = sizeof v;
        T::Portuguese = RegGetValueW(HKEY_CURRENT_USER, L"Software\\TheKOS", L"Language", RRF_RT_REG_SZ, nullptr, v, &size) == ERROR_SUCCESS && wcscmp(v, L"pt-BR") == 0;
    }

    // ---------- state ----------

    enum Id
    {
        IdNone = -1, IdOpen, IdPrevious, IdPlay, IdNext, IdMute, IdEdit, IdInfo, IdFull,
        IdMarkStart, IdMarkEnd, IdKeep, IdRemove, IdFast, IdExact, IdNoSound, IdSaveCopy, IdReplace, IdCancel,
        IdCleanCopy, IdCleanReplace, IdWithoutAdmin, IdSubtitles,
    };

    struct Button
    {
        int Id = IdNone;
        D2D1_RECT_F Rect{};
        std::wstring Label;  // a glyph of the icon font, or words
        std::wstring Tip;
        bool Words = false, Enabled = true, On = false, Primary = false;
    };

    /// What a save on the worker thread came to, handed back to the window.
    struct Saved
    {
        KosMedia::SaveResult Result;
        EditResult Edit;
        bool Replace = false, Clean = false, LeftInVideo = false, LostSubtitles = false;
        double At = 0; // where the video was, to go back there when the original is opened again
    };

    HWND g_window, g_tip;
    com_ptr<ID3D11Device> g_device;
    com_ptr<IDXGISwapChain1> g_chain;
    com_ptr<ID2D1Factory1> g_d2d;
    com_ptr<ID2D1DeviceContext> g_target;
    com_ptr<ID2D1Bitmap1> g_back; // the swap chain's back buffer, as Direct2D draws on it
    com_ptr<ID2D1SolidColorBrush> g_brush;
    com_ptr<IDWriteFactory> g_dw;
    com_ptr<IDWriteTextFormat> g_text, g_small, g_bold, g_icons, g_notice;
    float g_scale = 1; // pixels per design unit (the window's DPI / 96); the target's units are pixels

    Player g_player;
    std::wstring g_path;
    unsigned g_generation = 0;         // goes up with each file opened: what arrives for an older one is dropped
    long g_failure = 0;                // not 0: the file doesn't play, and this HRESULT says why
    bool g_notAFile = false;           // an address was given, not a file
    bool g_ready = false, g_soundChecked = false;
    double g_resumeAt = -1;            // not negative: go there once the file is ready (it was opened again)
    bool g_resumePaused = false;
    uint64_t g_fileSize = 0;
    std::unique_ptr<Movie> g_movie;    // what VideoCore reads in the file; null while its thread reads
    std::vector<int64_t> g_frames;     // each frame's time, for the step back; made when it is first needed
    std::vector<std::wstring> g_list;  // the folder's videos, in order
    std::wstring g_listFolder;

    bool g_info = false, g_edit = false, g_fullScreen = false, g_barsHidden = false, g_closing = false;
    WINDOWPLACEMENT g_placement{ sizeof(WINDOWPLACEMENT) };
    float g_infoScroll = 0, g_infoHeight = 0;
    bool g_withoutAdmin = false;       // the option "open without administrator rights" (media\Token.h), as it is saved
    double g_volume = 1;
    bool g_muted = false;
    ULONGLONG g_lastMove = 0, g_burstUntil = 0, g_lastSeek = 0;

    // the cut
    double g_markA = -1, g_markB = -1; // seconds; negative: not marked
    bool g_remove = false, g_exact = false, g_noSound = false;
    std::wstring g_planText;           // where the cut really falls, or why it can't be made
    bool g_canSave = false, g_planBad = false;
    bool g_saving = false, g_savingEncodes = false;
    std::atomic<bool> g_cancel{ false };
    std::atomic<int> g_percent{ 0 };

    std::vector<Button> g_buttons;
    D2D1_RECT_F g_seek{}, g_volumeBar{};
    float g_timeAt = 0;
    int g_hover = IdNone, g_pressed = IdNone, g_tipFor = IdNone;
    enum class Drag { None, Seek, Volume } g_drag = Drag::None;
    double g_dragTime = 0;
    KosMedia::Toast g_toast;

    // subtitles
    struct SubtitleTrack
    {
        std::wstring Path, Name;       // Path: the file, or "#n" for track n inside the video
        std::vector<Subs::Cue> Cues;
        std::wstring Why;              // not empty: listed and not shown, for this reason
        bool More = false;             // from the worker: these cues follow the ones already listed
    };
    std::vector<SubtitleTrack> g_subs;   // of the video on screen
    int g_sub = -1, g_lastSub = 0;       // the one shown (-1: off), and the one V turns back on
    bool g_subPicked = false;            // the person chose (or turned off) for this video: what arrives later doesn't change it
    std::atomic<unsigned> g_reading{ 0 };// g_generation, for the thread that reads the tracks inside: it stops when it moves on
    int64_t g_delay = 0;                 // ms; positive: later
    Subs::Choice g_choice;
    std::vector<size_t> g_cuesOn;        // the cues of the last paint
    com_ptr<IDWriteTextLayout> g_subLayout; // made again when the cues, the track or the room change
    std::wstring g_subKey;
    bool g_menuOpen = false;

    // The frame ticker: a thread that wakes the window once per screen refresh while a new frame may be waiting.
    HANDLE g_ticking;                  // set while it should run
    std::atomic<bool> g_quit{ false }, g_tickPending{ false };
    std::thread g_ticker;

    // ---------- layout ----------

    float Px(float units) { return std::round(units * g_scale); }
    D2D1_SIZE_F Client()
    {
        RECT r;
        GetClientRect(g_window, &r);
        return { static_cast<float>(r.right), static_cast<float>(r.bottom) };
    }
    float BottomHeight() { return Px(88); }
    float EditHeight() { return g_edit && !g_fullScreen ? Px(84) : 0; }
    float PanelWidth() { return g_info && !g_fullScreen ? (std::min)(Px(380), Client().width / 2) : 0; }
    /// In full screen the bar lies over the video and goes away while the mouse is still.
    bool BarsShown() { return !g_fullScreen || !g_barsHidden; }
    /// Where the video goes: above the bars and left of the info panel; the whole screen in full screen.
    D2D1_RECT_F Viewport()
    {
        const auto c = Client();
        if (g_fullScreen) return { 0, 0, c.width, c.height };
        return { 0, 0, (std::max)(1.0f, c.width - PanelWidth()), (std::max)(1.0f, c.height - BottomHeight() - EditHeight()) };
    }

    void Repaint() { InvalidateRect(g_window, nullptr, FALSE); }

    void Notice(std::wstring text, bool error = false)
    {
        g_toast.Show(std::move(text), error);
        SetTimer(g_window, TimerToast, 250, nullptr);
        Repaint();
    }

    /// Lets the frame ticker run while the video plays, and for `burst` milliseconds after a seek or a step (a paused video
    /// still gets its new frame). It rests otherwise: a paused or hidden window wakes nothing.
    void Wake(DWORD burst = 0)
    {
        if (burst)
        {
            g_burstUntil = GetTickCount64() + burst;
            SetTimer(g_window, TimerBurst, burst + 50, nullptr);
        }
        const bool playing = g_player.IsOpen() && !g_player.Paused() && !g_player.Ended();
        if (!IsIconic(g_window) && g_player.IsOpen() && (playing || GetTickCount64() < g_burstUntil)) SetEvent(g_ticking);
        else ResetEvent(g_ticking);
        // A file without a picture has no frames to move the clock.
        if (playing && !g_player.HasVideo()) SetTimer(g_window, TimerClock, 250, nullptr); else KillTimer(g_window, TimerClock);
    }

    // ---------- why something can't be done ----------

    std::wstring Why(Problem p)
    {
        switch (p)
        {
            case Problem::None: return L"";
            case Problem::Unreadable: return T::Unreadable();
            case Problem::NotMp4: return T::OnlyMp4();
            case Problem::Fragmented: return T::Fragmented();
            case Problem::Unsupported: return T::Protected();
            case Problem::TooBig: return T::TooBig();
            case Problem::NoVideo: return T::NoVideoTrack();
            case Problem::ManyVideos: return T::ManyVideos();
            case Problem::SoundFormat: return T::SoundFormat();
            case Problem::Empty: return T::NothingLeft();
            case Problem::TooShort: return T::TooShort();
            case Problem::Overlap: return T::Overlap();
            default: return Fmt(T::Damaged(), Name(p));
        }
    }

    /// Why this video can't be cut; empty when it can.
    std::wstring EditReason()
    {
        if (g_path.empty() || g_failure) return T::NothingToSave();
        if (!g_movie) return T::StillReading();
        return Why(g_movie->Error != Problem::None ? g_movie->Error : g_movie->CutError);
    }

    /// Why "remove all metadata" is off for this video; empty when it can be done.
    std::wstring CleanReason()
    {
        if (!g_movie) return T::StillReading();
        // The copy keeps the original's name ending and has no download mark (Zone.Identifier): a video's bytes under a
        // program's name (".hta") would come out as a program Windows no longer warns about. (A cut is always written as .mp4.)
        if (!ListedExtension(g_path)) return T::NotAVideoName();
        if (g_movie->Error != Problem::None) return g_movie->Error == Problem::NotMp4 ? std::wstring(T::MetadataUnknown()) : Why(g_movie->Error);
        if (g_movie->CleanError != Problem::None) return Why(g_movie->CleanError);
        return g_movie->Patches.empty() ? std::wstring(T::NothingToRemove()) : L"";
    }

    /// A cut's result is always an MP4 file: it can take the original's place only when the original is one.
    bool OriginalIsMp4()
    {
        const std::wstring extension = ExtensionOf(g_path);
        return _wcsicmp(extension.c_str(), L".mp4") == 0 || _wcsicmp(extension.c_str(), L".m4v") == 0;
    }

    std::wstring VideoCodec()
    {
        if (g_movie && g_movie->Error == Problem::None && g_movie->Video >= 0) return Code(g_movie->Tracks[static_cast<size_t>(g_movie->Video)].Codec);
        return ExtensionOf(g_path);
    }

    /// Why the video doesn't play.
    std::wstring ErrorText()
    {
        const HRESULT hr = g_failure;
        if (g_notAFile) return T::NotAFile();
        if (hr == HRESULT_FROM_WIN32(ERROR_FILE_NOT_FOUND) || hr == HRESULT_FROM_WIN32(ERROR_PATH_NOT_FOUND)) return T::NotFound();
        if (hr == E_ACCESSDENIED || hr == HRESULT_FROM_WIN32(ERROR_SHARING_VIOLATION)) return T::NoAccess();
        if (hr == HRESULT_FROM_WIN32(ERROR_MOD_NOT_FOUND)) return T::NoMediaFeatures();
        // The engine refused a file whose boxes VideoCore reads: the container is fine, so it is the video inside that has no decoder.
        if (hr == MF_E_UNSUPPORTED_BYTESTREAM_TYPE && g_movie && g_movie->Error == Problem::None && g_movie->Video >= 0) return Fmt(T::NoVideoDecoder(), VideoCodec().c_str());
        if (hr == MF_E_UNSUPPORTED_BYTESTREAM_TYPE) return T::UnknownFormat();
        if (hr == MF_E_TOPO_CODEC_NOT_FOUND) return Fmt(T::NoVideoDecoder(), VideoCodec().c_str());
        return Fmt(T::CantOpen(), static_cast<unsigned long>(hr));
    }

    /// The sound plays and the picture doesn't: the file has a video track Windows has no decoder for (HEVC or AV1 without
    /// Windows' extension). The window says so where the picture would be.
    bool NoPicture() { return g_ready && g_movie && g_movie->Error == Problem::None && g_movie->Video >= 0 && !g_player.HasVideo(); }

    // ---------- the cut's plan ----------

    bool Marked() { return g_markA >= 0 && g_markB > g_markA; }
    int64_t ToHnsTime(double seconds) { return static_cast<int64_t>(seconds * Hns + 0.5); }

    /// Where the cut really falls (a fast cut starts on a key frame), for the line under the buttons, and whether it can be saved.
    void Replan()
    {
        g_planText.clear();
        g_canSave = g_planBad = false;
        if (!g_movie || g_movie->Error != Problem::None || g_movie->CutError != Problem::None || g_movie->Video < 0) return;
        const Track& video = g_movie->Tracks[static_cast<size_t>(g_movie->Video)];
        if (!Marked())
        {
            g_canSave = g_noSound;
            g_planText = g_noSound ? T::WholeVideo() : (g_markA >= 0 || g_markB >= 0) ? T::MarksNeeded() : T::NothingToSave();
            return;
        }
        if (g_remove)
        {
            const Removal plan = PlanRemove(video, ToHnsTime(g_markA), ToHnsTime(g_markB), g_exact);
            g_planBad = plan.Error != Problem::None;
            g_planText = g_planBad ? Why(plan.Error) : Fmt(T::RemovalFalls(), ClockHns(plan.Before.End).c_str(), ClockHns(plan.After.Start).c_str(), ClockHns(plan.Duration).c_str());
        }
        else
        {
            const Cut plan = PlanKeep(video, ToHnsTime(g_markA), ToHnsTime(g_markB), g_exact);
            g_planBad = plan.Error != Problem::None;
            g_planText = g_planBad ? Why(plan.Error) : Fmt(T::CutFalls(), ClockHns(plan.Start).c_str(), ClockHns(plan.End).c_str(), ClockHns(plan.End - plan.Start).c_str());
        }
        g_canSave = !g_planBad;
    }

    // ---------- subtitles ----------

    std::vector<size_t> CuesNow()
    {
        if (g_sub < 0 || !g_player.IsOpen() || !g_player.HasVideo()) return {};
        return Subs::ActiveAt(g_subs[static_cast<size_t>(g_sub)].Cues, static_cast<int64_t>(g_player.Time() * 1000 + 0.5), g_delay);
    }

    void SelectSubtitle(int which, bool remember)
    {
        g_sub = which >= 0 && which < static_cast<int>(g_subs.size()) && g_subs[static_cast<size_t>(which)].Why.empty() ? which : -1;
        if (g_sub >= 0) g_lastSub = g_sub;
        g_subKey.clear();
        if (remember) { g_subPicked = true; g_choice.On = g_sub >= 0; Subs::SaveChoice(g_choice, VolumeKey); }
        Repaint();
    }

    void ToggleSubtitles()
    {
        int back = g_lastSub;
        if (back >= static_cast<int>(g_subs.size()) || !g_subs[static_cast<size_t>(back)].Why.empty())
            for (back = 0; back < static_cast<int>(g_subs.size()) && !g_subs[static_cast<size_t>(back)].Why.empty(); back++) {}
        if (g_sub >= 0 || back < static_cast<int>(g_subs.size())) SelectSubtitle(g_sub >= 0 ? -1 : back, true);
    }

    void DelaySubtitles(int64_t by)
    {
        if (g_sub < 0) return;
        g_delay = (std::max)(int64_t{ -3'600'000 }, (std::min)(int64_t{ 3'600'000 }, g_delay + by));
        std::wstring seconds = Fmt(g_delay ? L"%+.1f" : L"%.1f", g_delay / 1000.0);
        if (T::Portuguese) std::replace(seconds.begin(), seconds.end(), L'.', L',');
        Notice(Fmt(T::SubtitleDelay(), seconds.c_str()));
    }

    /// The file's index in the list; -1 when it isn't there.
    int SubtitleAt(const std::wstring& path)
    {
        for (size_t i = 0; i < g_subs.size(); i++) if (SamePath(g_subs[i].Path, path)) return static_cast<int>(i);
        return -1;
    }

    /// A file the user chose or dropped: read, listed and shown.
    void AddSubtitle(const std::wstring& path)
    {
        if (g_path.empty()) { Notice(T::SubtitleNoVideo(), true); return; }
        std::vector<Subs::Cue> cues;
        if (IsFilePath(path)) cues = Subs::Load(path.c_str());
        if (cues.empty()) { Notice(Fmt(T::SubtitleUnreadable(), NameOf(path).c_str()), true); return; }
        int at = SubtitleAt(path);
        if (at < 0) { g_subs.push_back({ path, NameOf(path), {} }); at = static_cast<int>(g_subs.size()) - 1; }
        g_subs[static_cast<size_t>(at)].Cues = std::move(cues);
        SelectSubtitle(at, true);
    }

    /// What the worker thread found (the files beside the video, then the tracks inside it, again as more is read).
    void SubtitlesFound(std::vector<SubtitleTrack>& found)
    {
        for (auto& t : found)
        {
            const int at = SubtitleAt(t.Path);
            if (at < 0) g_subs.push_back(std::move(t));
            else if (!t.More) g_subs[static_cast<size_t>(at)] = std::move(t);
            else
            {
                auto& cues = g_subs[static_cast<size_t>(at)].Cues;
                cues.insert(cues.end(), std::make_move_iterator(t.Cues.begin()), std::make_move_iterator(t.Cues.end()));
                const auto earlier = [](const Subs::Cue& a, const Subs::Cue& b) { return a.From < b.From; };
                if (!std::is_sorted(cues.begin(), cues.end(), earlier)) std::stable_sort(cues.begin(), cues.end(), earlier);
            }
        }
        g_subKey.clear();
        if (g_sub < 0 && !g_subPicked && g_choice.On)
            for (size_t i = 0; i < g_subs.size(); i++)
                if (g_subs[i].Why.empty()) { SelectSubtitle(static_cast<int>(i), false); break; }
        Repaint();
    }

    /// On the worker thread: the list for the window, from the tracks inside the video.
    std::vector<SubtitleTrack> Listed(const std::vector<Subs::Embedded>& inside)
    {
        wchar_t tag[LOCALE_NAME_MAX_LENGTH] = L"", language[128] = L"-";
        if (LCIDToLocaleName(MAKELCID(GetUserDefaultUILanguage(), SORT_DEFAULT), tag, ARRAYSIZE(tag), 0))
            GetLocaleInfoEx(tag, LOCALE_SNATIVELANGUAGENAME, language, ARRAYSIZE(language));
        std::vector<const Subs::Embedded*> order;
        for (const auto& t : inside) order.push_back(&t);
        // Windows' language first, then the file's default
        const auto rank = [&](const Subs::Embedded* t) { return Subs::LanguageName(t->Language).starts_with(language) ? 0 : t->Default ? 1 : 2; };
        std::stable_sort(order.begin(), order.end(), [&](const Subs::Embedded* a, const Subs::Embedded* b) { return rank(a) < rank(b); });
        std::vector<SubtitleTrack> list;
        for (const Subs::Embedded* t : order)
        {
            std::wstring name = Subs::LanguageName(t->Language);
            if (!t->Title.empty()) name += (name.empty() ? L"" : L" - ") + t->Title;
            if (name.empty() || std::any_of(list.begin(), list.end(), [&](const SubtitleTrack& o) { return o.Name == name; }))
                name += (name.empty() ? L"" : L", ") + Fmt(T::SubtitleTrack(), t->Number);
            const std::wstring why = t->Why == Subs::Unusable::Picture ? T::SubtitlePicture() : t->Why == Subs::Unusable::Format ? T::SubtitleFormat()
                : t->Why == Subs::Unusable::Compressed ? T::SubtitleCompressed() : L"";
            list.push_back({ L"#" + std::to_wstring(t->Number), std::move(name), t->Cues, why, t->More });
        }
        return list;
    }

    // ---------- the graphics device ----------

    void DropDevice()
    {
        g_brush = nullptr; g_back = nullptr; g_target = nullptr; g_chain = nullptr; g_device = nullptr;
    }

    bool MakeDevice(long& code)
    {
        if (g_device && g_chain && g_target && g_brush) return true;
        DropDevice();
        static const D3D_FEATURE_LEVEL levels[] = { D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0 };
        const UINT flags = D3D11_CREATE_DEVICE_BGRA_SUPPORT | D3D11_CREATE_DEVICE_VIDEO_SUPPORT;
        HRESULT hr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, flags, levels, 2, D3D11_SDK_VERSION, g_device.put(), nullptr, nullptr);
        // No GPU (a remote session, a virtual machine without one): Windows' software device still shows the video.
        if (FAILED(hr)) hr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_WARP, nullptr, flags, levels, 2, D3D11_SDK_VERSION, g_device.put(), nullptr, nullptr);
        com_ptr<IDXGIDevice1> dxgi;
        com_ptr<IDXGIAdapter> adapter;
        com_ptr<IDXGIFactory2> factory;
        com_ptr<ID2D1Device> device2d;
        if (SUCCEEDED(hr))
        {
            // The engine decodes on its own threads with this device.
            if (const auto threads = g_device.try_as<ID3D10Multithread>()) threads->SetMultithreadProtected(TRUE);
            hr = g_device->QueryInterface(IID_PPV_ARGS(dxgi.put()));
        }
        if (SUCCEEDED(hr)) hr = dxgi->GetAdapter(adapter.put());
        if (SUCCEEDED(hr)) hr = adapter->GetParent(IID_PPV_ARGS(factory.put()));
        if (SUCCEEDED(hr))
        {
            DXGI_SWAP_CHAIN_DESC1 d{};
            d.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
            d.SampleDesc.Count = 1;
            d.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
            d.BufferCount = 2;
            d.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
            d.AlphaMode = DXGI_ALPHA_MODE_IGNORE;
            hr = factory->CreateSwapChainForHwnd(g_device.get(), g_window, &d, nullptr, nullptr, g_chain.put());
        }
        if (SUCCEEDED(hr)) factory->MakeWindowAssociation(g_window, DXGI_MWA_NO_ALT_ENTER);
        if (SUCCEEDED(hr)) hr = g_d2d->CreateDevice(dxgi.get(), device2d.put());
        if (SUCCEEDED(hr)) hr = device2d->CreateDeviceContext(D2D1_DEVICE_CONTEXT_OPTIONS_NONE, g_target.put());
        if (SUCCEEDED(hr)) hr = g_target->CreateSolidColorBrush(D2D1::ColorF(Theme::Light), g_brush.put());
        if (FAILED(hr)) DropDevice();
        code = hr;
        return SUCCEEDED(hr);
    }

    /// The back buffer as Direct2D's target, made again after each resize.
    bool MakeBack()
    {
        if (g_back) return true;
        com_ptr<IDXGISurface> surface;
        const auto properties = D2D1::BitmapProperties1(D2D1_BITMAP_OPTIONS_TARGET | D2D1_BITMAP_OPTIONS_CANNOT_DRAW, D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_IGNORE), 96, 96);
        if (FAILED(g_chain->GetBuffer(0, IID_PPV_ARGS(surface.put()))) || FAILED(g_target->CreateBitmapFromDxgiSurface(surface.get(), &properties, g_back.put()))) return false;
        g_target->SetTarget(g_back.get());
        return true;
    }

    // ---------- opening ----------

    void SetTitle()
    {
        SetWindowTextW(g_window, g_path.empty() ? T::App() : (NameOf(g_path) + L" - " + T::App()).c_str());
    }

    void ResetCut()
    {
        g_markA = g_markB = -1;
        Replan();
    }

    /// Opens a video and plays it. sameFolder: the folder's list is still good (next, previous, the same file again).
    void OpenVideo(const std::wstring& path, bool sameFolder = false, bool play = true)
    {
        if (g_saving) { Notice(T::Busy(), true); return; }
        g_reading = ++g_generation;
        g_player.Close();
        const std::wstring previous = g_path;
        g_path = path;
        g_failure = 0;
        g_notAFile = g_ready = g_soundChecked = false;
        g_resumeAt = -1;
        g_movie.reset();
        g_frames.clear();
        g_fileSize = 0;
        g_infoScroll = 0;
        if (!sameFolder) g_list.clear();
        // the same file again (its original replaced, the device lost) keeps its subtitles, the one shown and the delay
        if (!SamePath(path, previous)) { g_subs.clear(); g_sub = -1; g_lastSub = 0; g_subPicked = false; g_delay = 0; g_subKey.clear(); }
        ResetCut();
        SetTitle();

        const HWND window = g_window;
        const unsigned generation = g_generation;
        // Files only: an address is never handed to anything that could fetch it.
        if (!IsFilePath(path)) { g_notAFile = true; g_failure = E_INVALIDARG; }
        else if (MakeDevice(g_failure))
        {
            WIN32_FILE_ATTRIBUTE_DATA data{};
            if (GetFileAttributesExW(path.c_str(), GetFileExInfoStandard, &data)) g_fileSize = (static_cast<uint64_t>(data.nFileSizeHigh) << 32) | data.nFileSizeLow;
            const auto notify = [window, generation](Player::Event e, long code)
            {
                PostMessageW(window, WM_APP_PLAYER, generation, static_cast<LPARAM>((static_cast<uint64_t>(e) << 32) | static_cast<uint32_t>(code)));
            };
            if (g_player.Open(path.c_str(), g_device.get(), play, notify, g_failure))
            {
                g_failure = 0;
                g_player.Volume(g_volume);
                g_player.Mute(g_muted);
            }
            // What the file carries (its tracks, its metadata, whether it can be cut), read beside the player: it never delays the first frame.
            std::thread([path, window, generation]
            {
                Movie* movie = nullptr;
                try { movie = new Movie(InspectPath(path.c_str())); } catch (...) {} // out of memory: the panel stays at "still reading"
                if (movie && !PostMessageW(window, WM_APP_MOVIE, generation, reinterpret_cast<LPARAM>(movie))) delete movie;
                // the subtitle files beside it, after: a slow folder delays neither the picture nor the panel
                try
                {
                    auto found = std::make_unique<std::vector<SubtitleTrack>>();
                    for (const auto& file : Subs::Beside(path))
                    {
                        auto cues = Subs::Load(file.Path.c_str());
                        if (cues.empty()) continue;
                        std::wstring name = Subs::Label(file);
                        // "film.srt" and "film.vtt" of one language: told apart by their ending
                        for (const auto& other : *found) if (other.Name == name) { name += L" " + ExtensionOf(file.Path); break; }
                        found->push_back({ file.Path, name, std::move(cues) });
                    }
                    const auto post = [&](std::unique_ptr<std::vector<SubtitleTrack>> list)
                    {
                        if (!list->empty() && PostMessageW(window, WM_APP_SUBTITLES, generation, reinterpret_cast<LPARAM>(list.get()))) list.release();
                    };
                    post(std::move(found));
                    const auto send = [&](const std::vector<Subs::Embedded>& inside)
                    {
                        post(std::make_unique<std::vector<SubtitleTrack>>(Listed(inside)));
                        return g_reading == generation;
                    };
                    if (g_reading == generation) Subs::ReadEmbedded(path.c_str(), send);
                }
                // out of memory: the video plays on, and the window says its subtitles couldn't be read
                catch (const std::exception&) { PostMessageW(window, WM_APP_SUBTITLES, generation, 0); }
            }).detach();
        }
        Wake(1500);
        Repaint();
    }

    /// The same file again, where it was (after its original was replaced, or the graphics device was lost).
    void Reopen(double at, bool paused)
    {
        const std::wstring path = g_path;
        if (path.empty()) return;
        OpenVideo(path, true, !paused);
        g_resumeAt = at;
        g_resumePaused = paused;
    }

    /// Once the engine and VideoCore have both read the file: sound the file has and Windows can't decode.
    void SayWhatIsMissing()
    {
        if (g_soundChecked || !g_ready || !g_movie || g_movie->Error != Problem::None) return;
        g_soundChecked = true;
        const Track* sound = nullptr;
        for (const Track& t : g_movie->Tracks)
            if (t.Kind == TrackKind::Audio && !sound) sound = &t;
        if (sound && !g_player.HasSound()) Notice(Fmt(T::NoSoundDecoder(), Code(sound->Codec).c_str()), true);
    }

    /// What was chosen or dropped: a subtitle file goes with the video on screen, anything else is a video.
    void OpenGiven(const std::wstring& path)
    {
        if (Subs::IsSubtitleName(path)) AddSubtitle(path); else OpenVideo(path);
    }

    // ---------- the folder ----------

    /// The folder's videos by name, the way Explorer sorts names.
    void BuildList()
    {
        g_list.clear();
        g_listFolder = FolderOf(g_path);
        if (g_listFolder.empty()) return;
        try
        {
            WIN32_FIND_DATAW found;
            const HANDLE find = FindFirstFileExW((g_listFolder + L"\\*").c_str(), FindExInfoBasic, &found, FindExSearchNameMatch, nullptr, FIND_FIRST_EX_LARGE_FETCH);
            if (find != INVALID_HANDLE_VALUE)
            {
                do if (!(found.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) && ListedExtension(found.cFileName)) g_list.push_back(g_listFolder + L"\\" + found.cFileName);
                while (FindNextFileW(find, &found));
                FindClose(find);
            }
            std::sort(g_list.begin(), g_list.end(), [](const std::wstring& a, const std::wstring& b) { return StrCmpLogicalW(a.c_str(), b.c_str()) < 0; });
            // a video under a name the list doesn't take: still a place to come back to
            if (std::none_of(g_list.begin(), g_list.end(), [](const std::wstring& f) { return SamePath(f, g_path); })) g_list.push_back(g_path);
        }
        catch (const std::bad_alloc&) { g_list.clear(); }
    }

    void StepFile(int by)
    {
        if (g_path.empty() || g_saving) return;
        if (g_list.empty() || !SamePath(g_listFolder, FolderOf(g_path))) BuildList();
        const int count = static_cast<int>(g_list.size());
        int at = -1;
        for (int i = 0; i < count; i++) if (SamePath(g_list[static_cast<size_t>(i)], g_path)) at = i;
        if (at < 0 || count < 2) return;
        OpenVideo(g_list[static_cast<size_t>(((at + by) % count + count) % count)], true);
    }

    // ---------- what the buttons do ----------

    void OpenDialog()
    {
        com_ptr<IFileOpenDialog> dialog;
        com_ptr<IShellItem> item;
        if (g_saving || FAILED(CoCreateInstance(CLSID_FileOpenDialog, nullptr, CLSCTX_ALL, IID_PPV_ARGS(dialog.put())))) return;
        std::wstring pattern;
        for (const auto& extension : Extensions()) pattern += (pattern.empty() ? L"*" : L";*") + extension;
        const COMDLG_FILTERSPEC filters[] = { { T::OpenFilter(), pattern.c_str() }, { T::AllFiles(), L"*.*" } };
        dialog->SetFileTypes(ARRAYSIZE(filters), filters);
        dialog->SetTitle(T::OpenTitle());
        PWSTR path = nullptr;
        if (SUCCEEDED(dialog->Show(g_window)) && SUCCEEDED(dialog->GetResult(item.put())) && SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)) && path)
        {
            const std::wstring chosen = path;
            CoTaskMemFree(path);
            OpenGiven(chosen);
        }
    }

    void SubtitleDialog()
    {
        com_ptr<IFileOpenDialog> dialog;
        com_ptr<IShellItem> item, folder;
        if (FAILED(CoCreateInstance(CLSID_FileOpenDialog, nullptr, CLSCTX_ALL, IID_PPV_ARGS(dialog.put())))) return;
        const COMDLG_FILTERSPEC filters[] = { { T::SubtitleFilter(), L"*.srt;*.vtt" } };
        dialog->SetFileTypes(ARRAYSIZE(filters), filters);
        dialog->SetTitle(T::SubtitleOpenTitle());
        if (SUCCEEDED(SHCreateItemFromParsingName(FolderOf(g_path).c_str(), nullptr, IID_PPV_ARGS(folder.put())))) dialog->SetFolder(folder.get());
        PWSTR path = nullptr;
        if (SUCCEEDED(dialog->Show(g_window)) && SUCCEEDED(dialog->GetResult(item.put())) && SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)) && path)
        {
            const std::wstring chosen = path;
            CoTaskMemFree(path);
            AddSubtitle(chosen);
        }
    }

    void SubtitleMenu()
    {
        const HMENU menu = CreatePopupMenu(), sizes = CreatePopupMenu();
        const auto item = [](HMENU into, UINT id, std::wstring text, bool checked)
        {
            for (size_t at = 0; (at = text.find(L'&', at)) != std::wstring::npos; at += 2) text.insert(at, 1, L'&'); // a name, not a shortcut
            AppendMenuW(into, MF_STRING | (checked ? MF_CHECKED : 0), id, text.c_str());
        };
        item(menu, 1, T::SubtitlesOff(), g_sub < 0);
        for (size_t i = 0; i < g_subs.size(); i++)
        {
            const SubtitleTrack& t = g_subs[i];
            item(menu, 100 + static_cast<UINT>(i), t.Why.empty() ? t.Name : t.Name + L" (" + t.Why + L")", g_sub == static_cast<int>(i));
            if (!t.Why.empty()) EnableMenuItem(menu, 100 + static_cast<UINT>(i), MF_BYCOMMAND | MF_GRAYED);
        }
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        item(menu, 2, T::SubtitlesOpen(), false);
        item(sizes, 10, T::SizeSmall(), g_choice.Size == 0);
        item(sizes, 11, T::SizeMedium(), g_choice.Size == 1);
        item(sizes, 12, T::SizeLarge(), g_choice.Size == 2);
        AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(sizes), T::SubtitleSize());
        POINT at{};
        for (const Button& b : g_buttons) if (b.Id == IdSubtitles) at = { static_cast<LONG>(b.Rect.right), static_cast<LONG>(b.Rect.top) };
        ClientToScreen(g_window, &at);
        const unsigned generation = g_generation;
        g_menuOpen = true;
        const UINT chosen = TrackPopupMenu(menu, TPM_RETURNCMD | TPM_RIGHTALIGN | TPM_BOTTOMALIGN, at.x, at.y, 0, g_window, nullptr);
        g_menuOpen = false;
        DestroyMenu(menu); // and its submenu
        if (generation != g_generation) return; // another file came while the menu was open
        if (chosen == 1) SelectSubtitle(-1, true);
        else if (chosen == 2) SubtitleDialog();
        else if (chosen >= 100) SelectSubtitle(static_cast<int>(chosen - 100), true);
        else if (chosen >= 10) { g_choice.Size = static_cast<int>(chosen - 10); Subs::SaveChoice(g_choice, VolumeKey); g_subKey.clear(); Repaint(); }
    }

    void TogglePlay()
    {
        if (!g_player.IsOpen()) return;
        if (g_player.Ended()) { g_player.Seek(0, true); g_player.Play(); }
        else if (g_player.Paused()) g_player.Play();
        else g_player.Pause();
        Wake(500);
        Repaint();
    }

    void SeekTo(double seconds, bool exact)
    {
        if (!g_player.IsOpen()) return;
        g_player.Seek((std::max)(0.0, (std::min)(seconds, g_player.Length())), exact);
        Wake(1500);
        Repaint();
    }

    void StepFrame(bool forward)
    {
        if (!g_player.IsOpen()) return;
        // Back: the engine's own step moves a fixed 1/24 s whatever the video's rate, so it is an exact seek into the frame
        // before, found in the file's own table when VideoCore read it (the MP4 family). Other formats take the engine's step.
        bool listed = false;
        int64_t target = -1;
        if (!forward && g_movie && g_movie->Error == Problem::None && g_movie->Video >= 0)
            try
            {
                if (g_frames.empty()) g_frames = FrameTimes(g_movie->Tracks[static_cast<size_t>(g_movie->Video)]);
                listed = !g_frames.empty();
                target = StepBack(g_frames, ToHnsTime(g_player.Time()), Player::LeastSeek);
            }
            catch (const std::bad_alloc&) {}
        if (target >= 0) { g_player.Pause(); g_player.Seek(static_cast<double>(target) / Hns, true); }
        else if (!listed) g_player.Step(forward); // listed and no target: the first frame is shown, there is none before
        Wake(1500);
        Repaint();
    }

    void SetVolume(double volume)
    {
        g_volume = (std::max)(0.0, (std::min)(1.0, volume));
        if (g_volume > 0) g_muted = false;
        g_player.Volume(g_volume);
        g_player.Mute(g_muted);
        Repaint();
    }

    void ToggleFullScreen()
    {
        g_fullScreen = !g_fullScreen;
        if (g_fullScreen)
        {
            MONITORINFO monitor{ sizeof monitor };
            GetWindowPlacement(g_window, &g_placement);
            GetMonitorInfoW(MonitorFromWindow(g_window, MONITOR_DEFAULTTONEAREST), &monitor);
            SetWindowLongW(g_window, GWL_STYLE, WS_POPUP | WS_VISIBLE);
            SetWindowPos(g_window, HWND_TOP, monitor.rcMonitor.left, monitor.rcMonitor.top, monitor.rcMonitor.right - monitor.rcMonitor.left, monitor.rcMonitor.bottom - monitor.rcMonitor.top, SWP_FRAMECHANGED);
            g_lastMove = GetTickCount64();
            SetTimer(g_window, TimerHide, 500, nullptr);
        }
        else
        {
            KillTimer(g_window, TimerHide);
            SetWindowLongW(g_window, GWL_STYLE, WS_OVERLAPPEDWINDOW | WS_VISIBLE);
            SetWindowPlacement(g_window, &g_placement);
            SetWindowPos(g_window, nullptr, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED);
        }
        g_barsHidden = false;
        Repaint();
    }

    void MarkHere(bool start)
    {
        if (!g_player.IsOpen() || !EditReason().empty()) return;
        (start ? g_markA : g_markB) = g_player.Time();
        // the two marks stay in order: marking a start after the end (or an end before the start) drops the other one
        if (g_markA >= 0 && g_markB >= 0 && g_markB <= g_markA) (start ? g_markB : g_markA) = -1;
        Replan();
        Repaint();
    }

    // ---------- saving ----------

    /// The worker's end, for both kinds of save: the result goes back to the window, which may be gone.
    void Hand(HWND window, std::unique_ptr<Saved> saved)
    {
        if (PostMessageW(window, WM_APP_SAVED, 0, reinterpret_cast<LPARAM>(saved.get()))) saved.release();
    }

    void BeginSave(bool replace, double& at, bool& paused)
    {
        g_saving = true;
        g_cancel = false;
        g_percent = 0;
        at = g_player.Time();
        paused = g_player.Paused();
        // The original can't be replaced while this window holds it open: it is opened again when the save ends, whatever its end.
        if (replace) { g_reading = ++g_generation; g_player.Close(); }
        else g_player.Pause();
        SetTimer(g_window, TimerProgress, 100, nullptr);
        Wake();
        Repaint();
    }

    /// Cuts and/or removes the sound: a new MP4 beside the original (the main button), or in the original's place.
    void SaveCut(bool replace)
    {
        if (g_saving || !g_canSave || !EditReason().empty() || (replace && !OriginalIsMp4())) return;
        EditJob job;
        job.From = g_path;
        job.Cut = !Marked() ? EditJob::Kind::None : g_remove ? EditJob::Kind::Remove : EditJob::Kind::Keep;
        job.A = ToHnsTime(g_markA);
        job.B = ToHnsTime(g_markB);
        job.Exact = g_exact;
        job.NoSound = g_noSound;
        const std::wstring original = g_path, suffix = Marked() ? T::SuffixCut() : T::SuffixNoSound();
        auto saved = std::make_unique<Saved>();
        saved->Replace = replace;
        for (const Track& t : g_movie->Tracks) if (t.Kind == TrackKind::Subtitle) saved->LostSubtitles = true;
        g_savingEncodes = job.Exact && Marked();
        bool paused = false;
        BeginSave(replace, saved->At, paused);
        g_resumePaused = paused;
        const HWND window = g_window;
        std::thread([job, original, suffix, replace, window, saved = std::move(saved)]() mutable
        {
            const auto write = [&](const std::wstring& path, const std::wstring& real)
            {
                job.From = real; // the original where the save found it (shell\media\Save.h): no junction is followed after that
                saved->Edit = WriteEdit(job, path.c_str(), [](double done) { g_percent = static_cast<int>(done * 100); return !g_cancel; });
                return saved->Edit.Error == EditError::None;
            };
            // The new file is opened again, by VideoCore and by Windows: the frames, the length and the sound tracks the cut
            // promised, nothing left that the cleaner removes, and no stream beside its data.
            const auto verify = [&](const std::wstring& path) { return CheckEdit(saved->Edit, path.c_str()) && !KosMedia::HasExtraStreams(path); };
            try { saved->Result = replace ? KosMedia::Replace(original, write, verify) : KosMedia::SaveCopy(original, suffix, L".mp4", write, verify); }
            catch (...) { saved->Result.Error = KosMedia::SaveError::Write; }
            Hand(window, std::move(saved));
        }).detach();
    }

    /// "Remove all metadata": a copy of the file without it (the video and the sound untouched), or in the original's place.
    /// The copy is read again before it is kept: anything left that could be removed is an error, and the copy is deleted.
    void SaveClean(bool replace)
    {
        if (g_saving || !g_movie || !CleanReason().empty()) return;
        const std::wstring original = g_path;
        auto saved = std::make_unique<Saved>();
        saved->Replace = replace;
        saved->Clean = true;
        // An encoder's mark inside the compressed video stays: the notice says so, it never says "removed" for it.
        for (const Finding& f : g_movie->Findings) if (!f.Removable) saved->LeftInVideo = true;
        g_savingEncodes = false;
        bool paused = false;
        BeginSave(replace, saved->At, paused);
        g_resumePaused = paused;
        const HWND window = g_window;
        std::thread([original, replace, window, saved = std::move(saved)]() mutable
        {
            Movie before;
            const auto write = [&](const std::wstring& path, const std::wstring& real) { return WriteClean(real.c_str(), path.c_str(), before); };
            const auto verify = [&](const std::wstring& path) { return IsClean(before, path.c_str()) && !KosMedia::HasExtraStreams(path); };
            try { saved->Result = replace ? KosMedia::Replace(original, write, verify) : KosMedia::SaveCopy(original, T::SuffixClean(), L"", write, verify); }
            catch (...) { saved->Result.Error = KosMedia::SaveError::Write; }
            Hand(window, std::move(saved));
        }).detach();
    }

    void SaveEnded(std::unique_ptr<Saved> saved)
    {
        g_saving = false;
        KillTimer(g_window, TimerProgress);
        if (g_closing) { DestroyWindow(g_window); return; }
        const KosMedia::SaveResult& result = saved->Result;
        const std::wstring name = NameOf(result.Path);
        bool error = true;
        std::wstring text;
        if (result.Ok())
        {
            error = false;
            if (saved->Clean) text = Fmt(saved->LeftInVideo ? T::CleanedButLeft() : T::CleanedAs(), name.c_str());
            else text = Fmt(saved->Replace ? T::Replaced() : T::SavedAs(), name.c_str()) + (saved->LostSubtitles ? std::wstring(L". ") + T::SubtitlesDropped() : L"");
        }
        else if (saved->Edit.Error == EditError::Canceled) { text = T::Canceled(); error = false; }
        else if (result.Error == KosMedia::SaveError::Verify) text = saved->Clean ? T::CleanLeftSomething() : T::CheckFailed();
        else if (result.Error == KosMedia::SaveError::Move) text = Fmt(T::CantReplace(), result.Code);
        else switch (saved->Edit.Error)
        {
            case EditError::Source: text = Why(saved->Edit.Plan); break;
            case EditError::Engine: text = Fmt(T::CantEncode(), static_cast<unsigned long>(saved->Edit.Code)); break;
            case EditError::Mismatch: text = T::NotAsPlanned(); break;
            case EditError::Clean: text = T::CheckFailed(); break;
            default: text = Fmt(T::CantWrite(), result.Code); break;
        }
        // A cut in the original's place is another timeline without the tracks inside: what was listed, and the delay, go.
        // Opened again, the files beside it are found as for any video.
        if (saved->Replace && !saved->Clean && result.Ok()) { g_subs.clear(); g_sub = -1; g_lastSub = 0; g_subPicked = false; g_delay = 0; g_subKey.clear(); }
        // The original was closed for the replace: opened again where it was, new or untouched.
        if (saved->Replace) Reopen(saved->At, g_resumePaused);
        else if (result.Ok()) g_list.clear(); // the copy is in the folder now: the list is made again when it is needed
        Notice(std::move(text), error);
    }

    // ---------- painting ----------

    void Fill(const D2D1_RECT_F& r, unsigned color, float radius = 0, float opacity = 1)
    {
        g_brush->SetColor(D2D1::ColorF(color, opacity));
        if (radius > 0) g_target->FillRoundedRectangle(D2D1::RoundedRect(r, radius, radius), g_brush.get());
        else g_target->FillRectangle(r, g_brush.get());
    }

    void Words(const std::wstring& text, IDWriteTextFormat* format, const D2D1_RECT_F& r, unsigned color, DWRITE_TEXT_ALIGNMENT align = DWRITE_TEXT_ALIGNMENT_LEADING)
    {
        format->SetTextAlignment(align);
        g_brush->SetColor(D2D1::ColorF(color));
        g_target->DrawTextW(text.c_str(), static_cast<UINT32>(text.size()), format, r, g_brush.get(), D2D1_DRAW_TEXT_OPTIONS_CLIP);
    }

    D2D1_SIZE_F Measure(const std::wstring& text, IDWriteTextFormat* format, float width)
    {
        com_ptr<IDWriteTextLayout> layout;
        DWRITE_TEXT_METRICS m{};
        if (SUCCEEDED(g_dw->CreateTextLayout(text.c_str(), static_cast<UINT32>(text.size()), format, width, 10000, layout.put()))) layout->GetMetrics(&m);
        return { std::ceil(m.widthIncludingTrailingWhitespace), std::ceil(m.height) };
    }

    /// Wrapped text; returns its height.
    float Paragraph(const std::wstring& text, IDWriteTextFormat* format, float x, float y, float width, unsigned color)
    {
        format->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_LEADING);
        const float height = Measure(text, format, width).height;
        Words(text, format, { x, y, x + width, y + height }, color);
        return height;
    }

    com_ptr<IDWriteTextFormat> Font(const wchar_t* family, float size, DWRITE_FONT_WEIGHT weight, bool centered = false)
    {
        com_ptr<IDWriteTextFormat> format;
        g_dw->CreateTextFormat(family, nullptr, weight, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL, size, L"en-us", format.put());
        if (format && centered) { format->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER); format->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER); }
        return format;
    }

    void MakeFonts()
    {
        g_scale = GetDpiForWindow(g_window) / 96.0f;
        g_subKey.clear();
        com_ptr<IDWriteFontCollection> fonts;
        UINT32 index = 0;
        BOOL fluent = FALSE;
        if (SUCCEEDED(g_dw->GetSystemFontCollection(fonts.put()))) fonts->FindFamilyName(L"Segoe Fluent Icons", &index, &fluent);
        g_text = Font(L"Segoe UI Variable Text", 14 * g_scale, DWRITE_FONT_WEIGHT_REGULAR);
        g_small = Font(L"Segoe UI Variable Text", 12 * g_scale, DWRITE_FONT_WEIGHT_REGULAR);
        g_bold = Font(L"Segoe UI Variable Text", 14 * g_scale, DWRITE_FONT_WEIGHT_BOLD);
        g_icons = Font(fluent ? L"Segoe Fluent Icons" : L"Segoe MDL2 Assets", 16 * g_scale, DWRITE_FONT_WEIGHT_REGULAR, true);
        g_notice = Font(L"Segoe UI Variable Text", 14, DWRITE_FONT_WEIGHT_REGULAR); // the notice is drawn in design units, scaled as a whole
        for (auto* format : { g_text.get(), g_small.get(), g_bold.get() }) if (format) format->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_NEAR);
    }

    Button& Add(int id, const wchar_t* label, const wchar_t* tip, float& x, float y, float width, float height)
    {
        Button b;
        b.Id = id; b.Label = label; b.Tip = tip;
        b.Rect = { x, y, x + width, y + height };
        x += width + Px(4);
        g_buttons.push_back(std::move(b));
        return g_buttons.back();
    }

    Button& AddWords(int id, const wchar_t* label, const wchar_t* tip, float& x, float y, float height)
    {
        Button& b = Add(id, label, tip, x, y, Measure(label, g_text.get(), 4000).width + Px(24), height);
        b.Words = true;
        return b;
    }

    /// Where every button and bar is, for this paint and for the mouse until the next one.
    void Layout()
    {
        g_buttons.clear();
        g_seek = g_volumeBar = {};
        if (!BarsShown()) return;
        const auto c = Client();
        const float size = Px(36), top = c.height - BottomHeight(), y = top + Px(44);
        const bool open = g_player.IsOpen(), paused = g_player.Paused() || g_player.Ended(), file = !g_path.empty() && !g_saving;
        g_seek = { Px(16), top + Px(8), c.width - Px(16), top + Px(36) };
        float x = Px(8);
        Add(IdOpen, L"\xE8E5", T::Open(), x, y, size, size).Enabled = !g_saving;
        Add(IdPrevious, L"\xE892", T::Previous(), x, y, size, size).Enabled = file;
        Add(IdPlay, paused ? L"\xE768" : L"\xE769", paused ? T::Play() : T::Pause(), x, y, size, size).Enabled = open;
        Add(IdNext, L"\xE893", T::Next(), x, y, size, size).Enabled = file;
        x += Px(8);
        Add(IdMute, g_muted || g_volume <= 0 ? L"\xE74F" : L"\xE767", g_muted ? T::Unmute() : T::Mute(), x, y, size, size);
        g_volumeBar = { x + Px(4), y, x + Px(94), y + size };
        g_timeAt = x + Px(110);
        // from the right edge inward
        float right = c.width - Px(8) - size;
        Add(IdFull, g_fullScreen ? L"\xE73F" : L"\xE740", g_fullScreen ? T::LeaveFullScreen() : T::FullScreen(), right, y, size, size);
        if (!g_subs.empty())
        {
            right = c.width - Px(8) - (g_fullScreen ? 2 * size + Px(4) : 4 * size + Px(12));
            Add(IdSubtitles, L"\xE7F0", T::Subtitles(), right, y, size, size).On = g_sub >= 0;
        }
        if (g_fullScreen) return;
        right = c.width - Px(8) - 2 * size - Px(4);
        Add(IdInfo, L"\xE946", T::Info(), right, y, size, size).On = g_info;
        right = c.width - Px(8) - 3 * size - Px(8);
        Add(IdEdit, L"\xE8C6", T::Edit(), right, y, size, size).On = g_edit;
        if (!g_edit) return;

        // The cut's bar, above. Off with the reason as every button's tip when this video can't be cut.
        const std::wstring why = EditReason();
        const bool can = why.empty() && !g_saving;
        const float ey = top - EditHeight() + Px(8);
        x = Px(8);
        const auto word = [&](int id, const wchar_t* label, const wchar_t* tip) -> Button&
        {
            Button& b = AddWords(id, label, why.empty() ? tip : why.c_str(), x, ey, size);
            b.Enabled = can;
            return b;
        };
        word(IdMarkStart, T::MarkStart(), T::MarkStartTip());
        word(IdMarkEnd, T::MarkEnd(), T::MarkEndTip());
        x += Px(8);
        word(IdKeep, T::Keep(), T::KeepTip()).On = !g_remove;
        word(IdRemove, T::Remove(), T::RemoveTip()).On = g_remove;
        x += Px(8);
        word(IdFast, T::Fast(), T::FastTip()).On = !g_exact;
        word(IdExact, T::Exact(), T::ExactTip()).On = g_exact;
        x += Px(8);
        word(IdNoSound, T::NoSound(), T::NoSound()).On = g_noSound;
        x += Px(8);
        if (g_saving) { AddWords(IdCancel, T::Cancel(), T::Busy(), x, ey, size); return; }
        Button& copy = word(IdSaveCopy, T::SaveCopy(), T::SaveCopyTip());
        copy.Primary = true;
        copy.Enabled = can && g_canSave;
        Button& replace = word(IdReplace, T::Replace(), OriginalIsMp4() ? T::ReplaceTip() : T::ReplaceOffFormat());
        replace.Enabled = can && g_canSave && OriginalIsMp4();
    }

    void PaintButtons()
    {
        for (const Button& b : g_buttons)
        {
            const bool hot = b.Enabled && (g_hover == b.Id || g_pressed == b.Id);
            const bool primary = b.Primary && b.Enabled;
            if (primary) Fill(b.Rect, Theme::Light, Px(6));
            else if (hot || b.On || b.Words) Fill(b.Rect, Theme::S2, Px(6)); // a word has its surface at rest too: it must not read as a label
            if (primary && hot) Fill(b.Rect, Theme::Dark, Px(6), 0.12f);
            else if (hot && b.Words) Fill(b.Rect, Theme::Light, Px(6), 0.08f);
            // a chosen word (Keep or Remove, Fast or Exact): a line under it, so the choice shows without the mouse
            if (b.On && b.Words) Fill({ b.Rect.left + Px(8), b.Rect.bottom - Px(4), b.Rect.right - Px(8), b.Rect.bottom - Px(2) }, b.Enabled ? Theme::Light : Theme::S3);
            const unsigned ink = !b.Enabled ? Theme::S3 : primary ? Theme::Dark : Theme::Light;
            if (b.Words)
            {
                const float h = Measure(b.Label, g_text.get(), 4000).height;
                Words(b.Label, g_text.get(), { b.Rect.left, (b.Rect.top + b.Rect.bottom - h) / 2, b.Rect.right, b.Rect.bottom }, ink, DWRITE_TEXT_ALIGNMENT_CENTER);
            }
            else Words(b.Label, g_icons.get(), b.Rect, ink, DWRITE_TEXT_ALIGNMENT_CENTER);
        }
    }

    /// The time the bar shows: where the mouse drags it, else where the video is.
    double ShownTime() { return g_drag == Drag::Seek ? g_dragTime : g_player.Time(); }

    void PaintBars()
    {
        if (!BarsShown()) return;
        const auto c = Client();
        const float top = c.height - BottomHeight(), edit = EditHeight();
        Fill({ 0, top - edit, c.width, c.height }, Theme::S1, 0, g_fullScreen ? 0.85f : 1);
        const double length = g_player.Length(), time = ShownTime();
        // the bar that seeks: what was played, the part marked for the cut, and where the video is
        const float left = g_seek.left, right = g_seek.right, middle = (g_seek.top + g_seek.bottom) / 2;
        const auto at = [&](double seconds) { return length > 0 ? left + static_cast<float>((std::max)(0.0, (std::min)(1.0, seconds / length))) * (right - left) : left; };
        Fill({ left, middle - Px(2), right, middle + Px(2) }, Theme::S2, Px(2));
        if (g_edit && !g_fullScreen && length > 0)
        {
            if (Marked()) Fill({ at(g_markA), middle - Px(7), at(g_markB), middle + Px(7) }, Theme::Light, Px(2), g_remove ? 0.18f : 0.32f);
            if (g_markA >= 0) Fill({ at(g_markA) - Px(1), middle - Px(10), at(g_markA) + Px(1), middle + Px(10) }, Theme::Light);
            if (g_markB >= 0) Fill({ at(g_markB) - Px(1), middle - Px(10), at(g_markB) + Px(1), middle + Px(10) }, Theme::Light);
        }
        if (length > 0)
        {
            Fill({ left, middle - Px(2), at(time), middle + Px(2) }, Theme::Light, Px(2));
            g_brush->SetColor(D2D1::ColorF(Theme::Light));
            g_target->FillEllipse(D2D1::Ellipse({ at(time), middle }, Px(6), Px(6)), g_brush.get());
        }
        // the volume
        const float vm = (g_volumeBar.top + g_volumeBar.bottom) / 2, level = g_muted ? 0 : static_cast<float>(g_volume);
        Fill({ g_volumeBar.left, vm - Px(2), g_volumeBar.right, vm + Px(2) }, Theme::S2, Px(2));
        Fill({ g_volumeBar.left, vm - Px(2), g_volumeBar.left + (g_volumeBar.right - g_volumeBar.left) * level, vm + Px(2) }, Theme::Light, Px(2));
        // the time
        if (g_player.IsOpen())
        {
            const std::wstring clock = Clock(time) + L" / " + Clock(length);
            const float h = Measure(clock, g_small.get(), 4000).height;
            Words(clock, g_small.get(), { g_timeAt, vm - h / 2, g_timeAt + Px(200), vm + h }, Theme::Light);
        }
        // the cut: where it really falls, or how far the writing is, or why this video can't be cut
        if (edit > 0)
        {
            const std::wstring why = EditReason();
            const std::wstring line = g_saving ? Fmt(g_savingEncodes ? T::Encoding() : T::Writing(), g_percent.load()) : !why.empty() ? why : g_planText;
            Words(line, g_small.get(), { Px(16), top - edit + Px(52), c.width - Px(16), top - Px(4) }, g_planBad && !g_saving ? Theme::Light : Theme::S3);
        }
    }

    const wchar_t* MarkName(Mark kind)
    {
        static const T::Pair* const names[] = { &T::MarkTitle, &T::MarkAuthor, &T::MarkComment, &T::MarkLocation, &T::MarkMake, &T::MarkModel, &T::MarkSoftware, &T::MarkDate, &T::MarkCover,
            &T::MarkChapters, &T::MarkXmp, &T::MarkDates, &T::MarkNames, &T::MarkEncoder, &T::MarkDataTrack, &T::MarkLeftover, &T::MarkOther, &T::MarkInVideo };
        const auto index = static_cast<size_t>(kind);
        return index < ARRAYSIZE(names) ? (*names[index])() : T::MarkOther();
    }

    /// The info panel: the file, what is in it, the metadata found, and "remove all metadata" (its buttons join g_buttons here).
    void PaintPanel()
    {
        const float width = PanelWidth();
        if (width <= 0) return;
        const auto c = Client();
        const float left = c.width - width, bottom = c.height - BottomHeight() - EditHeight();
        Fill({ left, 0, c.width, bottom }, Theme::S1);
        g_target->PushAxisAlignedClip({ left, 0, c.width, bottom }, D2D1_ANTIALIAS_MODE_ALIASED);
        const float x = left + Px(16), w = width - Px(32);
        float y = Px(16) - g_infoScroll;
        const auto title = [&](const wchar_t* text) { y += Paragraph(text, g_bold.get(), x, y, w, Theme::Light) + Px(10); };
        const auto note = [&](const std::wstring& text) { y += Paragraph(text, g_small.get(), x, y, w, Theme::S3) + Px(10); };
        const auto row = [&](const std::wstring& label, const std::wstring& value)
        {
            y += Paragraph(label, g_small.get(), x, y, w, Theme::S3);
            y += Paragraph(value, g_text.get(), x, y, w, Theme::Light) + Px(8);
        };
        title(T::InfoTitle());
        if (!g_path.empty())
        {
            const bool read = g_movie && g_movie->Error == Problem::None;
            row(T::InfoFile(), NameOf(g_path));
            if (g_fileSize) row(T::InfoSize(), Bytes(g_fileSize));
            if (g_player.Length() > 0) row(T::InfoLength(), Clock(g_player.Length()));
            unsigned pictureWidth = 0, pictureHeight = 0;
            bool sound = false;
            if (read)
                for (const Track& t : g_movie->Tracks)
                {
                    const double seconds = t.Timescale ? static_cast<double>(t.Duration) / t.Timescale : 0;
                    if (t.Kind == TrackKind::Video) row(T::InfoVideo(), Fmt(T::VideoFormat(), Code(t.Codec).c_str(), t.Width, t.Height, seconds > 0 ? t.Samples / seconds : 0.0));
                    if (t.Kind == TrackKind::Audio) { row(T::InfoSound(), Fmt(T::SoundFormatLine(), Code(t.Codec).c_str(), t.SampleRate, t.Channels)); sound = true; }
                }
            else if (g_player.Size(pictureWidth, pictureHeight)) row(T::InfoVideo(), Fmt(L"%u x %u", pictureWidth, pictureHeight));
            if (read && !sound) row(T::InfoSound(), T::InfoNoSound());

            y += Px(8);
            title(T::MetadataTitle());
            if (!g_movie) note(T::StillReading());
            else if (!read) note(CleanReason());
            else
            {
                if (g_movie->Findings.empty()) note(T::MetadataNone());
                for (const Finding& f : g_movie->Findings)
                {
                    std::wstring value = Wide(f.Value);
                    // what the cleaner leaves is said here, before anything is removed: it is never reported as removed
                    if (!f.Removable) value += (value.empty() ? L"" : L" - ") + std::wstring(f.Kind == Mark::InVideo ? T::StaysInVideo() : T::Stays());
                    row(std::wstring(MarkName(f.Kind)) + (f.Name.empty() ? L"" : L" (" + Wide(f.Name) + L")"), value.empty() ? L"-" : value);
                }
            }
            y += Px(8);
            // The two buttons, off with the reason as their tip when this file's metadata can't be removed (a format the cleaner
            // doesn't rewrite, a damaged file, nothing to remove). Shown when wholly inside the panel: the list above may be long.
            const std::wstring why = CleanReason();
            const float size = Px(36);
            if (y >= 0 && y + 2 * size + Px(8) <= bottom)
            {
                float bx = x;
                Button& copy = AddWords(IdCleanCopy, T::RemoveMetadata(), why.empty() ? T::RemoveMetadataTip() : why.c_str(), bx, y, size);
                copy.Primary = true;
                copy.Enabled = why.empty() && !g_saving;
                bx = x;
                AddWords(IdCleanReplace, T::Replace(), why.empty() ? T::ReplaceTip() : why.c_str(), bx, y + size + Px(8), size).Enabled = why.empty() && !g_saving;
            }
            y += 2 * size + Px(16);
            if (read && !why.empty()) note(why); // not read: the reason is already above the buttons
        }
        // The one saved option, the same value for this app and KOS Photos (shell\media\Token.h). It counts from the next start.
        {
            const wchar_t* option = g_withoutAdmin ? T::WithoutAdminOn() : T::WithoutAdminOff();
            const float height = Px(36);
            y += Px(8);
            float bx = x;
            if (y >= 0 && y + height <= bottom) AddWords(IdWithoutAdmin, option, option, bx, y, height).On = g_withoutAdmin;
            y += height + Px(8);
            note(T::WithoutAdminNote());
        }
        g_infoHeight = y + g_infoScroll + Px(16);
        g_target->PopAxisAlignedClip();
    }

    /// Where the picture goes inside the viewport: as large as it fits, its shape kept.
    bool PictureRect(RECT& where)
    {
        unsigned width = 0, height = 0;
        if (!g_player.Size(width, height)) return false;
        const auto v = Viewport();
        const float scale = (std::min)((v.right - v.left) / width, (v.bottom - v.top) / height);
        const float w = (std::max)(1.0f, std::floor(width * scale)), h = (std::max)(1.0f, std::floor(height * scale));
        where.left = static_cast<LONG>(v.left + std::floor((v.right - v.left - w) / 2));
        where.top = static_cast<LONG>(v.top + std::floor((v.bottom - v.top - h) / 2));
        where.right = where.left + static_cast<LONG>(w);
        where.bottom = where.top + static_cast<LONG>(h);
        return true;
    }

    void DeviceLost()
    {
        // the graphics device went away (a driver update, a remote session): everything made on it is made again
        const double at = g_player.Time();
        const bool paused = g_player.Paused();
        g_player.Close();
        DropDevice();
        if (!g_path.empty() && !g_failure && !g_saving) Reopen(at, paused);
        Repaint();
    }

    /// White with a dark outline, at the bottom of the picture and centred; above the controls while they lie over the video.
    void PaintSubtitles(const RECT& picture)
    {
        if (g_cuesOn.empty()) return;
        const auto v = Viewport();
        const float room = std::floor((v.right - v.left) * 0.92f);
        static const float Sizes[] = { 0.036f, 0.048f, 0.064f };
        const float size = std::round((std::max)(Px(12), (v.bottom - v.top) * Sizes[g_choice.Size]));
        std::wstring key = Fmt(L"%d %.0f %.0f", g_sub, size, room);
        for (size_t i : g_cuesOn) key += Fmt(L" %zu", i);
        if (key != g_subKey || !g_subLayout)
        {
            std::wstring text;
            std::vector<Subs::Run> runs;
            for (size_t i : g_cuesOn)
            {
                const Subs::Cue& cue = g_subs[static_cast<size_t>(g_sub)].Cues[i];
                if (!text.empty()) text += L'\n';
                for (Subs::Run run : cue.Runs) { run.Start += static_cast<uint32_t>(text.size()); runs.push_back(run); }
                text += cue.Text;
            }
            g_subLayout = nullptr;
            const auto format = Font(L"Segoe UI Variable Text", size, DWRITE_FONT_WEIGHT_SEMI_BOLD);
            if (!format) return;
            format->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER);
            if (FAILED(g_dw->CreateTextLayout(text.c_str(), static_cast<UINT32>(text.size()), format.get(), room, 10000, g_subLayout.put()))) return;
            for (const Subs::Run& run : runs)
            {
                if (run.Italic) g_subLayout->SetFontStyle(DWRITE_FONT_STYLE_ITALIC, { run.Start, run.Length });
                if (run.Bold) g_subLayout->SetFontWeight(DWRITE_FONT_WEIGHT_EXTRA_BOLD, { run.Start, run.Length });
            }
            g_subKey = std::move(key);
        }
        DWRITE_TEXT_METRICS m{};
        if (FAILED(g_subLayout->GetMetrics(&m))) return;
        float bottom = (std::min)(static_cast<float>(picture.bottom), v.bottom);
        if (g_fullScreen && BarsShown()) bottom = (std::min)(bottom, Client().height - BottomHeight());
        // the notice (the delay's, above all) is at the bottom too: the lines move above it while it is there
        if (g_toast.Visible()) bottom = (std::min)(bottom, Client().height - (g_fullScreen ? 0 : BottomHeight() + EditHeight()) - Px(68));
        const float x = std::floor((v.left + v.right - room) / 2), y = std::floor((std::max)(v.top, bottom - (v.bottom - v.top) * 0.03f - m.height));
        const float outline = (std::max)(1.5f, size / 14);
        g_target->PushAxisAlignedClip(v, D2D1_ANTIALIAS_MODE_ALIASED);
        g_brush->SetColor(D2D1::ColorF(0, 0.9f));
        for (int i = 0; i < 16; i++)
        {
            const float angle = i * 3.14159265f / 8;
            g_target->DrawTextLayout({ x + outline * std::cos(angle), y + outline * std::sin(angle) }, g_subLayout.get(), g_brush.get());
        }
        g_brush->SetColor(D2D1::ColorF(0xFFFFFF));
        g_target->DrawTextLayout({ x, y }, g_subLayout.get(), g_brush.get());
        g_target->PopAxisAlignedClip();
    }

    void Paint()
    {
        long code = 0;
        const auto c = Client();
        if (c.width < 1 || c.height < 1 || !MakeDevice(code) || !MakeBack()) return;
        Layout();
        g_cuesOn = CuesNow();
        g_target->BeginDraw();
        g_target->Clear(D2D1::ColorF(Theme::Dark));
        HRESULT hr = g_target->EndDraw();
        // the video, straight from the engine into the back buffer; then the bars over it
        RECT picture{};
        const bool shown = SUCCEEDED(hr) && g_player.IsOpen() && !g_failure && PictureRect(picture);
        if (shown)
        {
            com_ptr<ID3D11Texture2D> buffer;
            if (SUCCEEDED(g_chain->GetBuffer(0, IID_PPV_ARGS(buffer.put())))) g_player.Draw(buffer.get(), picture);
        }
        g_target->BeginDraw();
        if (!shown)
        {
            const auto v = Viewport();
            const std::wstring text = g_path.empty() ? std::wstring(T::Empty()) : g_failure ? ErrorText() : NoPicture() ? Fmt(T::NoVideoDecoder(), VideoCodec().c_str()) : L"";
            const float width = (std::min)(Px(560), v.right - v.left - Px(32));
            const auto size = Measure(text, g_text.get(), width);
            Words(text, g_text.get(), { (v.left + v.right - width) / 2, (v.top + v.bottom - size.height) / 2, (v.left + v.right + width) / 2, v.bottom }, g_path.empty() ? Theme::S3 : Theme::Light, DWRITE_TEXT_ALIGNMENT_CENTER);
        }
        if (shown) PaintSubtitles(picture);
        PaintPanel();
        PaintBars();
        PaintButtons();
        if (g_toast.Visible())
        {
            g_target->SetTransform(D2D1::Matrix3x2F::Scale(g_scale, g_scale));
            KosMedia::DrawToast(g_target.get(), g_dw.get(), g_notice.get(), g_brush.get(), g_toast, { c.width / g_scale, (c.height - (g_fullScreen ? 0 : BottomHeight() + EditHeight())) / g_scale });
            g_target->SetTransform(D2D1::Matrix3x2F::Identity());
        }
        if (SUCCEEDED(hr)) hr = g_target->EndDraw(); else g_target->EndDraw();
        if (SUCCEEDED(hr)) hr = g_chain->Present(1, 0);
        if (hr == D2DERR_RECREATE_TARGET || hr == DXGI_ERROR_DEVICE_REMOVED || hr == DXGI_ERROR_DEVICE_RESET) DeviceLost();
    }

    // ---------- input ----------

    bool Inside(const D2D1_RECT_F& r, int x, int y) { return x >= r.left && x < r.right && y >= r.top && y < r.bottom; }

    int ButtonAt(int x, int y)
    {
        for (const Button& b : g_buttons) if (Inside(b.Rect, x, y)) return b.Enabled ? b.Id : IdNone;
        return IdNone;
    }

    void HideTip()
    {
        KillTimer(g_window, TimerTip);
        TOOLINFOW tool{ sizeof tool, TTF_IDISHWND | TTF_TRACK | TTF_ABSOLUTE, g_window, reinterpret_cast<UINT_PTR>(g_window) };
        SendMessageW(g_tip, TTM_TRACKACTIVATE, FALSE, reinterpret_cast<LPARAM>(&tool));
        g_tipFor = IdNone;
    }

    /// The tip of the button under the mouse, disabled ones too (a disabled button's tip says why).
    void ShowTip()
    {
        POINT mouse;
        GetCursorPos(&mouse);
        ScreenToClient(g_window, &mouse);
        for (const Button& b : g_buttons)
            if (Inside(b.Rect, mouse.x, mouse.y) && !b.Tip.empty())
            {
                TOOLINFOW tool{ sizeof tool, TTF_IDISHWND | TTF_TRACK | TTF_ABSOLUTE, g_window, reinterpret_cast<UINT_PTR>(g_window) };
                std::wstring tip = b.Tip;
                tool.lpszText = tip.data();
                // above the button: the buttons are at the bottom of the window
                POINT over{ static_cast<LONG>(b.Rect.left), static_cast<LONG>(b.Rect.top - Px(34)) };
                ClientToScreen(g_window, &over);
                SendMessageW(g_tip, TTM_SETMAXTIPWIDTH, 0, static_cast<LPARAM>(Px(360)));
                SendMessageW(g_tip, TTM_UPDATETIPTEXTW, 0, reinterpret_cast<LPARAM>(&tool));
                SendMessageW(g_tip, TTM_TRACKPOSITION, 0, MAKELPARAM(over.x, over.y));
                SendMessageW(g_tip, TTM_TRACKACTIVATE, TRUE, reinterpret_cast<LPARAM>(&tool));
                g_tipFor = b.Id;
                return;
            }
    }

    void Press(int id)
    {
        const auto choose = [](bool& what, bool value) { what = value; Replan(); Repaint(); };
        switch (id)
        {
            case IdOpen: OpenDialog(); break;
            case IdPrevious: StepFile(-1); break;
            case IdNext: StepFile(1); break;
            case IdPlay: TogglePlay(); break;
            case IdMute: g_muted = !g_muted; g_player.Mute(g_muted); Repaint(); break;
            case IdEdit: g_edit = !g_edit; Repaint(); break;
            case IdInfo: g_info = !g_info; Repaint(); break;
            case IdFull: ToggleFullScreen(); break;
            case IdMarkStart: MarkHere(true); break;
            case IdMarkEnd: MarkHere(false); break;
            case IdKeep: choose(g_remove, false); break;
            case IdRemove: choose(g_remove, true); break;
            case IdFast: choose(g_exact, false); break;
            case IdExact: choose(g_exact, true); break;
            case IdNoSound: choose(g_noSound, !g_noSound); break;
            case IdSaveCopy: SaveCut(false); break;
            case IdReplace: SaveCut(true); break;
            case IdCancel: g_cancel = true; break;
            case IdSubtitles: SubtitleMenu(); break;
            case IdCleanCopy: SaveClean(false); break;
            case IdCleanReplace: SaveClean(true); break;
            case IdWithoutAdmin: if (KosMedia::SetOpenWithoutAdmin(!g_withoutAdmin)) g_withoutAdmin = !g_withoutAdmin; Repaint(); break;
            default: break;
        }
    }

    double TimeAt(int x)
    {
        const float span = g_seek.right - g_seek.left;
        return span > 0 ? (std::max)(0.0f, (std::min)(1.0f, (x - g_seek.left) / span)) * g_player.Length() : 0;
    }

    void DragTo(int x, bool last)
    {
        if (g_drag == Drag::Volume)
        {
            const float span = g_volumeBar.right - g_volumeBar.left;
            if (span > 0) SetVolume((x - g_volumeBar.left) / span);
        }
        else if (g_drag == Drag::Seek)
        {
            g_dragTime = TimeAt(x);
            // while the mouse moves: key frames only, and not more often than the engine can follow
            const ULONGLONG now = GetTickCount64();
            if (last || now - g_lastSeek >= 60) { g_lastSeek = now; SeekTo(g_dragTime, last); }
            else Repaint();
        }
    }

    void Key(WPARAM key)
    {
        const bool control = GetKeyState(VK_CONTROL) < 0;
        if (control)
        {
            switch (key)
            {
                case 'O': OpenDialog(); break;
                case 'S': if (g_edit) SaveCut(false); break;
                case 'I': Press(IdInfo); break;
                case 'E': if (!g_fullScreen) Press(IdEdit); break;
                default: break;
            }
            return;
        }
        switch (key)
        {
            case VK_SPACE: TogglePlay(); break;
            case VK_LEFT: SeekTo(g_player.Time() - 5, true); break;
            case VK_RIGHT: SeekTo(g_player.Time() + 5, true); break;
            case VK_OEM_COMMA: StepFrame(false); break;
            case VK_OEM_PERIOD: StepFrame(true); break;
            case VK_UP: SetVolume(g_volume + 0.05); break;
            case VK_DOWN: SetVolume(g_volume - 0.05); break;
            case VK_HOME: SeekTo(0, true); break;
            case VK_END: SeekTo(g_player.Length(), true); break;
            case 'M': Press(IdMute); break;
            case 'V': ToggleSubtitles(); break;
            case 'G': DelaySubtitles(-100); break;
            case 'H': DelaySubtitles(100); break;
            case VK_F11: ToggleFullScreen(); break;
            case VK_ESCAPE: if (g_saving) g_cancel = true; else if (g_fullScreen) ToggleFullScreen(); break;
            case VK_PRIOR: StepFile(-1); break;
            case VK_NEXT: StepFile(1); break;
            case 'I': if (g_edit && !g_fullScreen) MarkHere(true); break;
            case 'O': if (g_edit && !g_fullScreen) MarkHere(false); break;
            default: break;
        }
    }

    LRESULT CALLBACK WindowProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
    {
        const int x = GET_X_LPARAM(lParam), y = GET_Y_LPARAM(lParam);
        switch (message)
        {
            case WM_NCCREATE:
                g_window = window; // messages arrive before CreateWindowExW returns
                return DefWindowProcW(window, message, wParam, lParam);
            case WM_PAINT:
            {
                PAINTSTRUCT paint;
                BeginPaint(window, &paint);
                Paint();
                EndPaint(window, &paint);
                return 0;
            }
            case WM_ERASEBKGND: return 1;
            case WM_SIZE:
                if (g_chain && wParam != SIZE_MINIMIZED)
                {
                    // nothing may hold the back buffer while its size changes
                    g_target->SetTarget(nullptr);
                    g_back = nullptr;
                    g_chain->ResizeBuffers(0, 0, 0, DXGI_FORMAT_UNKNOWN, 0);
                }
                Wake();
                Repaint();
                return 0;
            case WM_DPICHANGED:
            {
                const RECT* suggested = reinterpret_cast<const RECT*>(lParam);
                MakeFonts();
                SetWindowPos(window, nullptr, suggested->left, suggested->top, suggested->right - suggested->left, suggested->bottom - suggested->top, SWP_NOZORDER | SWP_NOACTIVATE);
                return 0;
            }
            case WM_GETMINMAXINFO:
                reinterpret_cast<MINMAXINFO*>(lParam)->ptMinTrackSize = { static_cast<LONG>(Px(880)), static_cast<LONG>(Px(480)) };
                return 0;
            case WM_TIMER:
                if (wParam == TimerToast) { if (!g_toast.Visible()) { KillTimer(window, TimerToast); Repaint(); } }
                else if (wParam == TimerTip) { KillTimer(window, TimerTip); ShowTip(); }
                else if (wParam == TimerBurst) { KillTimer(window, TimerBurst); Wake(); }
                else if (wParam == TimerProgress || wParam == TimerClock) Repaint();
                else if (wParam == TimerHide)
                {
                    // full screen: the bar goes away after the mouse has been still for a while over a playing video
                    const bool still = GetTickCount64() - g_lastMove > 2500 && g_drag == Drag::None && g_hover == IdNone && !g_menuOpen && !g_player.Paused();
                    if (g_fullScreen && still && !g_barsHidden) { g_barsHidden = true; HideTip(); SetCursor(nullptr); Repaint(); }
                }
                return 0;
            case WM_APP_TICK:
                g_tickPending = false;
                // a frame that hasn't changed (a still screen recording) still has its subtitle come and go on time
                if (g_player.NewFrame() || (g_sub >= 0 && CuesNow() != g_cuesOn)) Paint();
                return 0;
            case WM_APP_PLAYER:
            {
                if (wParam != g_generation) return 0; // for a file that isn't on screen anymore
                const auto event = static_cast<Player::Event>(static_cast<uint64_t>(lParam) >> 32);
                if (event == Player::Event::Failed)
                {
                    g_failure = static_cast<long>(static_cast<uint32_t>(lParam));
                    g_player.Close();
                }
                else if (event == Player::Event::Ready)
                {
                    g_ready = true;
                    if (g_resumeAt >= 0) { g_player.Seek(g_resumeAt, true); g_resumeAt = -1; }
                    SayWhatIsMissing();
                }
                Wake(1500);
                Repaint();
                return 0;
            }
            case WM_APP_MOVIE:
            {
                std::unique_ptr<Movie> movie(reinterpret_cast<Movie*>(lParam));
                if (wParam != g_generation) return 0;
                g_movie = std::move(movie);
                Replan();
                SayWhatIsMissing();
                Repaint();
                return 0;
            }
            case WM_APP_SUBTITLES:
            {
                std::unique_ptr<std::vector<SubtitleTrack>> found(reinterpret_cast<std::vector<SubtitleTrack>*>(lParam));
                if (wParam != g_generation) return 0;
                if (found) SubtitlesFound(*found); else Notice(Fmt(T::SubtitleUnreadable(), NameOf(g_path).c_str()), true);
                return 0;
            }
            case WM_APP_SAVED:
                SaveEnded(std::unique_ptr<Saved>(reinterpret_cast<Saved*>(lParam)));
                return 0;
            case WM_DROPFILES:
            {
                wchar_t path[MAX_PATH * 2];
                const HDROP drop = reinterpret_cast<HDROP>(wParam);
                if (DragQueryFileW(drop, 0, path, ARRAYSIZE(path))) OpenGiven(path);
                DragFinish(drop);
                SetForegroundWindow(window);
                return 0;
            }
            case WM_SETCURSOR:
                if (g_fullScreen && g_barsHidden && LOWORD(lParam) == HTCLIENT) { SetCursor(nullptr); return TRUE; }
                return DefWindowProcW(window, message, wParam, lParam);
            case WM_MOUSEMOVE:
            {
                TRACKMOUSEEVENT track{ sizeof track, TME_LEAVE, window, 0 };
                TrackMouseEvent(&track);
                g_lastMove = GetTickCount64();
                if (g_barsHidden) { g_barsHidden = false; Repaint(); }
                if (g_drag != Drag::None) { DragTo(x, false); return 0; }
                const int over = ButtonAt(x, y);
                if (over != g_hover) { g_hover = over; Repaint(); }
                // the tip follows the button under the mouse, disabled or not
                int under = IdNone;
                for (const Button& b : g_buttons) if (Inside(b.Rect, x, y)) under = b.Id;
                if (under != g_tipFor) { HideTip(); if (under != IdNone) { g_tipFor = under; SetTimer(window, TimerTip, 500, nullptr); } }
                return 0;
            }
            case WM_MOUSELEAVE:
                HideTip();
                if (g_hover != IdNone) { g_hover = IdNone; Repaint(); }
                return 0;
            case WM_LBUTTONDBLCLK:
            {
                bool onButton = false;
                for (const Button& b : g_buttons) if (Inside(b.Rect, x, y)) onButton = true;
                if (!onButton && Inside(Viewport(), x, y) && !Inside(g_seek, x, y) && !Inside(g_volumeBar, x, y) && (!BarsShown() || y < Client().height - BottomHeight() - EditHeight()))
                {
                    // the first click of the two paused (or played): put that back, and change the full screen
                    TogglePlay();
                    ToggleFullScreen();
                    return 0;
                }
                [[fallthrough]]; // on a button or a bar it is one more click
            }
            case WM_LBUTTONDOWN:
            {
                HideTip();
                SetFocus(window);
                bool onButton = false;
                for (const Button& b : g_buttons) if (Inside(b.Rect, x, y)) onButton = true;
                if (onButton) { g_pressed = ButtonAt(x, y); SetCapture(window); Repaint(); }
                else if (g_player.IsOpen() && !g_saving && Inside(g_seek, x, y)) { g_drag = Drag::Seek; SetCapture(window); DragTo(x, false); }
                else if (Inside(g_volumeBar, x, y)) { g_drag = Drag::Volume; SetCapture(window); DragTo(x, false); }
                else if (Inside(Viewport(), x, y) && (!BarsShown() || y < Client().height - BottomHeight() - EditHeight())) TogglePlay();
                return 0;
            }
            case WM_LBUTTONUP:
            {
                const int pressed = g_pressed;
                const Drag drag = g_drag;
                if (drag != Drag::None) DragTo(x, true);
                g_pressed = IdNone;
                g_drag = Drag::None;
                if (GetCapture() == window) ReleaseCapture();
                if (pressed != IdNone && ButtonAt(x, y) == pressed) Press(pressed);
                Repaint();
                return 0;
            }
            case WM_CAPTURECHANGED:
                g_pressed = IdNone;
                g_drag = Drag::None;
                return 0;
            case WM_MOUSEWHEEL:
            {
                POINT at{ x, y };
                ScreenToClient(window, &at);
                const float notches = GET_WHEEL_DELTA_WPARAM(wParam) / static_cast<float>(WHEEL_DELTA);
                if (PanelWidth() > 0 && at.x >= Client().width - PanelWidth())
                {
                    const float visible = Client().height - BottomHeight() - EditHeight();
                    g_infoScroll = (std::max)(0.0f, (std::min)(g_infoScroll - notches * Px(60), g_infoHeight - visible));
                    Repaint();
                }
                else SetVolume(g_volume + notches * 0.05);
                return 0;
            }
            case WM_KEYDOWN:
                Key(wParam);
                return 0;
            case WM_CLOSE:
                if (g_saving)
                {
                    // a file is being written: it is canceled (nothing half written is left) and the window closes when that is done
                    g_closing = true;
                    g_cancel = true;
                    ShowWindow(window, SW_HIDE);
                    return 0;
                }
                DestroyWindow(window);
                return 0;
            case WM_ENDSESSION: // Windows signing out or shutting down ends the process without WM_DESTROY
                if (wParam) SaveVolume({ g_volume, g_muted });
                return 0;
            case WM_DESTROY:
                SaveVolume({ g_volume, g_muted }); // the volume the user left, for the next video (Player.h)
                g_quit = true;
                SetEvent(g_ticking);
                if (g_ticker.joinable()) g_ticker.join();
                g_player.Close();
                PostQuitMessage(0);
                return 0;
            default: return DefWindowProcW(window, message, wParam, lParam);
        }
    }
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, PWSTR commandLine, int show)
{
    if (FAILED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED | COINIT_DISABLE_OLE1DDE))) return 1;
    // KOS Setup, the KOS image's first boot and /publish, as an administrator: tell Windows what KOS Video opens, or take that back
    // (Register.h). Without the rights nothing is asked for: it fails, and the exit code says so.
    if (const int asked = RegisterArgument(commandLine))
    {
        if (asked < 0) return 1; // an option it doesn't know: an error, never a file to open in a window
        wchar_t exe[MAX_PATH * 2] = L"";
        PWSTR programs = nullptr;
        const DWORD length = GetModuleFileNameW(nullptr, exe, ARRAYSIZE(exe));
        bool ok = length > 0 && length < ARRAYSIZE(exe) && SUCCEEDED(SHGetKnownFolderPath(FOLDERID_CommonPrograms, 0, nullptr, &programs));
        if (ok) ok = asked == 1 ? Register(HKEY_LOCAL_MACHINE, exe, programs) : Unregister(HKEY_LOCAL_MACHINE, programs);
        CoTaskMemFree(programs);
        return ok ? 0 : 1;
    }
    // The option "open without administrator rights": asked first thing, before any file is opened and before the window exists.
    if (KosMedia::LeaveAdmin()) return 0;
    g_withoutAdmin = KosMedia::OpenWithoutAdmin();
    ReadLanguage();
    const SavedVolume saved = ReadVolume(); // before any video opens: the player starts at it
    g_volume = saved.Volume;
    g_muted = saved.Muted;
    g_choice = Subs::ReadChoice(VolumeKey);
    // the subtitle menu dark like the window (uxtheme by ordinal, Windows 10 1903 and later: 135 is SetPreferredAppMode, 2 dark)
    if (const HMODULE theme = LoadLibraryExW(L"uxtheme.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32))
        if (const auto dark = reinterpret_cast<int (WINAPI*)(int)>(GetProcAddress(theme, MAKEINTRESOURCEA(135)))) dark(2);
    if (FAILED(D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, g_d2d.put())) ||
        FAILED(DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory), reinterpret_cast<IUnknown**>(g_dw.put())))) return 1;
    g_ticking = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    if (!g_ticking) return 1;

    WNDCLASSEXW windowClass{ sizeof windowClass };
    windowClass.style = CS_DBLCLKS;
    windowClass.lpfnWndProc = WindowProc;
    windowClass.hInstance = instance;
    windowClass.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    windowClass.hIcon = LoadIconW(instance, MAKEINTRESOURCEW(1));
    windowClass.hbrBackground = static_cast<HBRUSH>(GetStockObject(BLACK_BRUSH));
    windowClass.lpszClassName = L"KosVideo";
    if (!RegisterClassExW(&windowClass)) return 1;
    g_window = CreateWindowExW(WS_EX_ACCEPTFILES, windowClass.lpszClassName, T::App(), WS_OVERLAPPEDWINDOW, CW_USEDEFAULT, CW_USEDEFAULT, 0, 0, nullptr, nullptr, instance, nullptr);
    if (!g_window) return 1;
    const BOOL dark = TRUE;
    DwmSetWindowAttribute(g_window, DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof dark);
    MakeFonts();
    SetWindowPos(g_window, nullptr, 0, 0, static_cast<int>(Px(1100)), static_cast<int>(Px(720)), SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
    g_tip = CreateWindowExW(WS_EX_TOPMOST, TOOLTIPS_CLASSW, nullptr, TTS_NOPREFIX | TTS_ALWAYSTIP, 0, 0, 0, 0, g_window, nullptr, instance, nullptr);
    TOOLINFOW tool{ sizeof tool, TTF_IDISHWND | TTF_TRACK | TTF_ABSOLUTE, g_window, reinterpret_cast<UINT_PTR>(g_window) };
    wchar_t none[] = L"";
    tool.lpszText = none;
    SendMessageW(g_tip, TTM_ADDTOOLW, 0, reinterpret_cast<LPARAM>(&tool));

    // Once per screen refresh, while a frame may be waiting, the window is asked to look for it. Nothing runs while paused.
    const HWND window = g_window;
    g_ticker = std::thread([window]
    {
        while (!g_quit)
        {
            WaitForSingleObject(g_ticking, INFINITE);
            if (g_quit) break;
            if (FAILED(DwmFlush())) Sleep(8);
            if (!g_tickPending.exchange(true)) PostMessageW(window, WM_APP_TICK, 0, 0);
        }
    });

    // the video to open: the first argument (Explorer's "Open with" and a double click pass the file's path)
    int count = 0;
    if (wchar_t** arguments = CommandLineToArgvW(GetCommandLineW(), &count))
    {
        if (count > 1 && arguments[1][0])
        {
            wchar_t full[MAX_PATH * 2] = L"";
            const std::wstring given = arguments[1];
            const DWORD length = given.find(L"://") == std::wstring::npos ? GetFullPathNameW(arguments[1], ARRAYSIZE(full), full, nullptr) : 0;
            OpenVideo(length > 0 && length < ARRAYSIZE(full) ? full : given);
        }
        LocalFree(arguments);
    }
    ShowWindow(g_window, show);

    MSG message;
    while (GetMessageW(&message, nullptr, 0, 0) > 0)
    {
        TranslateMessage(&message);
        DispatchMessageW(&message);
    }
    return 0;
}
