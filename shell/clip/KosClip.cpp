// KOS Clip: KOS's clipboard history (C++, no .NET). KOS Engine keeps it running with Explorer's own token while it is chosen in KOS
// Toolbox (HKCU\Software\TheKOS\Clip, Enabled = 1). Nothing is injected anywhere: it listens to the clipboard, and it sends Ctrl+V to
// the program behind when an item is chosen. It needs neither Windows' clipboard service (cbdhsvc) nor TextInputHost.exe.
// - The listener has a thread of its own: a program slow to hand over what it copied never holds the window. What the owner marked as
//   private, or what comes from an ignored program, is never read (Take).
// - The window's thread owns the history. Pictures become PNG on a low priority thread, not while a full-screen game runs.
// - Only the pinned items reach the disk, encrypted for the user (%LocalAppData%\KOS\Clip\pinned.bin). No network, no log.
// - Closed, there is no timer and no drawing resource; the text is drawn once per row and each frame only puts the rows together, with
//   the processor (no video driver in the process).
#include "ClipCore.h"
#include <windowsx.h>
#include <d2d1.h>
#include <dwrite.h>
#include <dwmapi.h>
#include <oleacc.h>
#include <shellscalingapi.h>
#include <shellapi.h>
#include <shlobj.h>
#include <werapi.h>
#include <wincodec.h>
#include <winrt/base.h>
#include <atomic>
#include <cmath>
#include <deque>
#include <map>
#include <mutex>
#include <thread>
#include "../start/RowMotion.h"
#include "Text.h"

using winrt::com_ptr;
using namespace KosClip;
using KosStart::Glide;
using KosStart::GlideAt;
using KosStart::GlideBusy;
using KosStart::GlideTo;

namespace
{
    const wchar_t WindowClass[] = L"KosClip.Window", SettingsKey[] = L"Software\\TheKOS\\Clip";
    const UINT WmTaken = WM_APP + 1, WmPicture = WM_APP + 2, WmPreview = WM_APP + 3, WmRetryKey = WM_APP + 4, WmMenuEnded = WM_APP + 5;
    const UINT_PTR PasteTimer = 1, CaretTimer = 2, FocusTimer = 3;
    HWND g_window, g_listener;
    HINSTANCE g_instance;
    bool g_perf;            // --perf: timings (never contents) to %TEMP%\KosClip-perf.txt
    LARGE_INTEGER g_freq;
    double Now() { LARGE_INTEGER t; QueryPerformanceCounter(&t); return t.QuadPart * 1000.0 / g_freq.QuadPart; }

    void Perf(const wchar_t* format, ...)
    {
        if (!g_perf) return;
        wchar_t line[256], path[MAX_PATH];
        va_list args; va_start(args, format); vswprintf_s(line, format, args); va_end(args);
        if (!GetTempPathW(MAX_PATH, path)) return;
        wcscat_s(path, L"KosClip-perf.txt");
        FILE* f = nullptr;
        if (_wfopen_s(&f, path, L"a, ccs=UTF-8") == 0) { fwprintf(f, L"%s\n", line); fclose(f); }
    }

    // ---------- settings ----------
    std::mutex g_settingsLock;                // the listener reads the list and the pause
    std::vector<std::wstring> g_ignored;
    std::atomic<ULONGLONG> g_pausedUntil{ 0 }; // GetTickCount64; ~0: until turned back on
    bool Paused() { return GetTickCount64() < g_pausedUntil; }

    DWORD Dword(const wchar_t* name)
    {
        DWORD v = 0, size = sizeof v;
        return RegGetValueW(HKEY_CURRENT_USER, SettingsKey, name, RRF_RT_REG_DWORD, nullptr, &v, &size) == ERROR_SUCCESS ? v : 0;
    }
    void ReadIgnored()
    {
        std::vector<std::wstring> list = KnownManagers();
        DWORD size = 0;
        if (RegGetValueW(HKEY_CURRENT_USER, SettingsKey, L"Ignored", RRF_RT_REG_MULTI_SZ, nullptr, nullptr, &size) == ERROR_SUCCESS && size < 65536)
        {
            std::wstring text(size / 2 + 2, L'\0');
            size = static_cast<DWORD>(text.size() * 2);
            if (RegGetValueW(HKEY_CURRENT_USER, SettingsKey, L"Ignored", RRF_RT_REG_MULTI_SZ, nullptr, text.data(), &size) == ERROR_SUCCESS)
            {
                list.clear();
                for (const wchar_t* p = text.c_str(); *p; p += wcslen(p) + 1) list.push_back(p);
            }
        }
        std::lock_guard g(g_settingsLock);
        g_ignored = list;
    }
    void WriteIgnored(const std::vector<std::wstring>& list)
    {
        std::wstring text;
        for (const auto& l : list) if (!l.empty()) { text += l; text += L'\0'; }
        text += L'\0';
        RegSetKeyValueW(HKEY_CURRENT_USER, SettingsKey, L"Ignored", REG_MULTI_SZ, text.data(), static_cast<DWORD>(text.size() * 2));
        ReadIgnored();
    }

    bool g_hotkey;
    DWORD g_hotkeyChoice = ~0u;
    /// The shortcut chosen in KOS Toolbox. Another program (or Windows' own history, until the restart that ends it) may hold it:
    /// "HotkeyTaken" then says which choice failed, for the Toolbox and the engine's notice, and it is tried again at each copy.
    void TakeHotkey()
    {
        const DWORD choice = Dword(L"HotkeyChoice");
        if (g_hotkey && choice == g_hotkeyChoice) return;
        if (g_hotkey) UnregisterHotKey(g_window, 1);
        const auto& key = HotkeyOf(choice);
        g_hotkey = RegisterHotKey(g_window, 1, key.Modifiers | MOD_NOREPEAT, key.Key) != FALSE;
        g_hotkeyChoice = choice;
        const DWORD taken = g_hotkey ? 0 : choice + 1;
        if (Dword(L"HotkeyTaken") != taken) RegSetKeyValueW(HKEY_CURRENT_USER, SettingsKey, L"HotkeyTaken", REG_DWORD, &taken, sizeof taken);
    }

    // ---------- the pinned items' file ----------
    std::wstring LocalData()
    {
        wchar_t* p = nullptr;
        std::wstring dir;
        if (SUCCEEDED(SHGetKnownFolderPath(FOLDERID_LocalAppData, 0, nullptr, &p))) dir = std::wstring(p) + L"\\KOS";
        CoTaskMemFree(p);
        return dir;
    }
    std::wstring PinnedPath() { return LocalData() + L"\\Clip\\pinned.bin"; }
    History g_history;

    Bytes ReadFileBytes(const std::wstring& path, long long max)
    {
        Bytes bytes;
        const HANDLE f = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, 0, nullptr);
        if (f == INVALID_HANDLE_VALUE) return bytes;
        LARGE_INTEGER size{};
        DWORD read = 0;
        if (GetFileSizeEx(f, &size) && size.QuadPart > 0 && size.QuadPart < max)
        {
            bytes.resize(static_cast<size_t>(size.QuadPart));
            if (!ReadFile(f, bytes.data(), static_cast<DWORD>(bytes.size()), &read, nullptr) || read != bytes.size()) bytes.clear();
        }
        CloseHandle(f);
        return bytes;
    }
    bool g_pinnedKept = true; // false: the file is there and couldn't be read or put aside, so nothing is written over it
    void LoadPinned()
    {
        const auto path = PinnedPath();
        if (GetFileAttributesW(path.c_str()) == INVALID_FILE_ATTRIBUTES) return;
        WIN32_FILE_ATTRIBUTE_DATA about{};
        Bytes file;
        for (int t = 0; t < 20 && (file = ReadFileBytes(path, 1ll << 30)).empty(); t++) // a backup or an antivirus may hold it for a moment
        {
            if (GetFileAttributesExW(path.c_str(), GetFileExInfoStandard, &about) && !about.nFileSizeLow && !about.nFileSizeHigh) break;
            Sleep(50);
        }
        if (file.empty() && (about.nFileSizeLow || about.nFileSizeHigh)) { g_pinnedKept = false; return; }
        // One that can't be read is put aside, never written over: it may be another Windows account's, from a copied profile.
        if (!file.empty() && g_history.Load(file)) return;
        for (int n = 1; n < 10; n++) if (MoveFileExW(path.c_str(), (path + L".unreadable" + (n > 1 ? std::to_wstring(n) : L"")).c_str(), 0)) return; // an earlier one stays
        g_pinnedKept = false;
    }
    bool SavePinned()
    {
        if (!g_pinnedKept) return false;
        const auto path = PinnedPath(), temp = path + L".tmp";
        SHCreateDirectoryExW(nullptr, path.substr(0, path.find_last_of(L'\\')).c_str(), nullptr);
        const auto file = g_history.Save();
        if (file.empty()) return false;
        const HANDLE f = CreateFileW(temp.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, 0, nullptr);
        if (f == INVALID_HANDLE_VALUE) return false;
        DWORD written = 0;
        const bool ok = WriteFile(f, file.data(), static_cast<DWORD>(file.size()), &written, nullptr) && written == file.size() && FlushFileBuffers(f);
        CloseHandle(f);
        return ok && MoveFileExW(temp.c_str(), path.c_str(), MOVEFILE_REPLACE_EXISTING);
    }

    // ---------- the listener's thread ----------
    std::mutex g_takenLock;
    std::vector<ItemPtr> g_taken; // from the listener to the window's thread
    const UINT FormatHtml = RegisterClipboardFormatW(L"HTML Format"), FormatRtf = RegisterClipboardFormatW(L"Rich Text Format"), FormatPng = RegisterClipboardFormatW(L"PNG"),
        FormatExclude = RegisterClipboardFormatW(L"ExcludeClipboardContentFromMonitorProcessing"), FormatCanInclude = RegisterClipboardFormatW(L"CanIncludeInClipboardHistory"),
        FormatIgnore = RegisterClipboardFormatW(L"Clipboard Viewer Ignore"), FormatEffect = RegisterClipboardFormatW(CFSTR_PREFERREDDROPEFFECT);

    std::wstring ImagePath(HWND window)
    {
        DWORD pid = 0;
        if (!window || !GetWindowThreadProcessId(window, &pid)) return {};
        const HANDLE p = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid);
        if (!p) return {};
        wchar_t path[MAX_PATH * 2]; DWORD n = static_cast<DWORD>(std::size(path));
        const bool ok = QueryFullProcessImageNameW(p, 0, path, &n);
        CloseHandle(p);
        return ok ? path : L"";
    }
    /// What the program calls itself (its file description), else its file's name.
    std::wstring ProgramName(const std::wstring& path)
    {
        static std::map<std::wstring, std::wstring> known; // the listener's thread only
        if (const auto at = known.find(path); at != known.end()) return at->second;
        if (known.size() > 64) known.clear();
        std::wstring name = path.substr(path.find_last_of(L'\\') + 1);
        if (_wcsicmp(name.c_str(), L"KosStart.exe") == 0) name = L"KOS Start"; // no version resource; what the phone shares comes through it
        else if (const auto dot = name.find_last_of(L'.'); dot != std::wstring::npos) name.resize(dot);
        DWORD zero = 0;
        if (const DWORD size = GetFileVersionInfoSizeW(path.c_str(), &zero); size && size < 1 << 20)
        {
            Bytes data(size);
            struct { WORD Language, Page; }* lang = nullptr;
            UINT n = 0;
            wchar_t* text = nullptr, block[64];
            if (GetFileVersionInfoW(path.c_str(), 0, size, data.data()) && VerQueryValueW(data.data(), L"\\VarFileInfo\\Translation", reinterpret_cast<void**>(&lang), &n) && n >= 4)
            {
                swprintf_s(block, L"\\StringFileInfo\\%04x%04x\\FileDescription", lang->Language, lang->Page);
                if (VerQueryValueW(data.data(), block, reinterpret_cast<void**>(&text), &n) && n > 1 && *text) name.assign(text, wcsnlen(text, std::min(n, 48u)));
            }
        }
        return known[path] = name;
    }

    /// A format's bytes, at most max; empty when it isn't there or is larger.
    template <class Use> void WithData(UINT format, Use use)
    {
        const HANDLE h = GetClipboardData(format);
        if (!h) return;
        if (const void* p = GlobalLock(h)) { use(p, GlobalSize(h)); GlobalUnlock(h); }
    }

    const uint8_t PngSignature[] = { 0x89, 'P', 'N', 'G', 0x0D, 0x0A, 0x1A, 0x0A };
    std::shared_ptr<const Bytes> TakePicture(uint64_t& hash)
    {
        auto raw = std::make_shared<Bytes>();
        const size_t max = 160 * 1024 * 1024; // two 4K screens in one picture
        if (IsClipboardFormatAvailable(FormatPng))
            WithData(FormatPng, [&](const void* p, size_t size) { if (size > sizeof PngSignature && size <= max && memcmp(p, PngSignature, sizeof PngSignature) == 0) raw->assign(static_cast<const uint8_t*>(p), static_cast<const uint8_t*>(p) + size); });
        if (raw->empty())
            WithData(CF_DIB, [&](const void* p, size_t size)
            {
                BITMAPINFOHEADER h;
                if (size < sizeof h || size > max) return;
                memcpy(&h, p, sizeof h);
                if (h.biSize < sizeof h || h.biSize > size || h.biClrUsed > 256 || h.biCompression == BI_JPEG || h.biCompression == BI_PNG) return;
                const DWORD masks = h.biSize == sizeof h && h.biCompression == BI_BITFIELDS ? 12 : 0, palette = 4 * (h.biClrUsed ? h.biClrUsed : h.biBitCount <= 8 ? 1u << h.biBitCount : 0);
                BITMAPFILEHEADER file{ 0x4D42, static_cast<DWORD>(sizeof(BITMAPFILEHEADER) + size), 0, 0, static_cast<DWORD>(sizeof(BITMAPFILEHEADER)) + h.biSize + masks + palette };
                if (file.bfOffBits >= file.bfSize) return;
                raw->reserve(sizeof file + size);
                raw->assign(reinterpret_cast<const uint8_t*>(&file), reinterpret_cast<const uint8_t*>(&file + 1));
                raw->insert(raw->end(), static_cast<const uint8_t*>(p), static_cast<const uint8_t*>(p) + size);
            });
        if (raw->empty()) return nullptr;
        hash = HashOf(raw->data(), raw->size());
        return raw;
    }

    std::wstring g_copier; // who made the last change, asked as it came: the owner, else the program in front (the listener's thread only)
    /// Reads the clipboard once; false: another program holds it, try again soon. The marks and the program are looked at before
    /// anything of the content is asked for.
    bool Take()
    {
        static DWORD last;
        const DWORD sequence = GetClipboardSequenceNumber();
        if (sequence == last) return true;
        if (Paused()) { last = sequence; return true; }
        const HWND owner = GetClipboardOwner();
        if (owner == g_window) { last = sequence; return true; } // what was chosen here
        if (owner && IsHungAppWindow(owner)) return false;
        if (!OpenClipboard(g_listener)) return false;
        struct Closer { ~Closer() { CloseClipboard(); } } closer;
        last = GetClipboardSequenceNumber();
        DWORD can = 0; bool read = false;
        const bool hasCan = IsClipboardFormatAvailable(FormatCanInclude);
        if (hasCan) WithData(FormatCanInclude, [&](const void* p, size_t size) { if (size >= sizeof can) { memcpy(&can, p, sizeof can); read = true; } });
        if (Private(IsClipboardFormatAvailable(FormatExclude), IsClipboardFormatAvailable(FormatIgnore), hasCan, read ? &can : nullptr)) return true;
        // Who copied: the clipboard's owner, asked again now that it can't change. Without one, the one noted when
        // the copy was made, and the program in front now must not be an ignored one either. One that can't be told isn't kept.
        const HWND by = GetClipboardOwner();
        if (by == g_window) return true;
        const auto path = by ? ImagePath(by) : g_copier;
        if (path.empty()) return true;
        auto item = std::make_shared<Item>();
        item->Exe = path.substr(path.find_last_of(L'\\') + 1);
        {
            const auto now = by ? std::wstring() : ImagePath(GetForegroundWindow());
            std::lock_guard g(g_settingsLock);
            if (Listed(g_ignored, item->Exe) || Listed(g_ignored, now.substr(now.find_last_of(L'\\') + 1))) return true;
        }
        if (IsClipboardFormatAvailable(CF_HDROP))
        {
            item->What = Kind::Files;
            WithData(CF_HDROP, [&](const void* p, size_t size) { FilesOf(p, size, item->Text); });
        }
        else if (IsClipboardFormatAvailable(CF_UNICODETEXT))
        {
            WithData(CF_UNICODETEXT, [&](const void* p, size_t size) { if (size <= MaxText + 2) item->Text.assign(static_cast<const wchar_t*>(p), wcsnlen(static_cast<const wchar_t*>(p), size / 2)); });
            if (!item->Text.empty())
            {
                item->What = KindOf(item->Text);
                for (const auto& [format, to] : { std::pair{ FormatHtml, &item->Html }, { FormatRtf, &item->Rtf } })
                    if (IsClipboardFormatAvailable(format))
                        WithData(format, [&](const void* p, size_t size) { if (size <= MaxText) to->assign(static_cast<const char*>(p), strnlen(static_cast<const char*>(p), size)); });
            }
        }
        else if (IsClipboardFormatAvailable(FormatPng) || IsClipboardFormatAvailable(CF_DIB))
        {
            item->What = Kind::Image;
            item->Raw = TakePicture(item->Hash);
        }
        if (item->Text.empty() && !item->Raw) return true;
        item->App = ProgramName(path);
        FILETIME now; GetSystemTimeAsFileTime(&now);
        item->Time = static_cast<uint64_t>(now.dwHighDateTime) << 32 | now.dwLowDateTime;
        { std::lock_guard g(g_takenLock); g_taken.push_back(item); }
        PostMessageW(g_window, WmTaken, 0, 0);
        return true;
    }

    LRESULT CALLBACK ListenerProc(HWND h, UINT m, WPARAM w, LPARAM l)
    {
        // A moment after the change, not at once: a program that opens the clipboard several times in a row for one copy isn't
        // refused in the middle, and a burst of copies is read about 16 times a second.
        static bool waiting; static UINT tries;
        if (m == WM_CLIPBOARDUPDATE)
        {
            tries = 0;
            const HWND owner = GetClipboardOwner();
            g_copier = ImagePath(owner ? owner : GetForegroundWindow());
            if (!waiting) waiting = SetTimer(h, 1, 60, nullptr) != 0;
            PostMessageW(g_window, WmRetryKey, 0, 0);
            return 0;
        }
        if (m == WM_TIMER)
        {
            KillTimer(h, 1);
            waiting = false;
            bool done = true;
            try { done = Take(); } catch (const std::exception&) {} // this one isn't kept
            if (!done && ++tries < 20) waiting = SetTimer(h, 1, 60 * tries, nullptr) != 0;
            return 0;
        }
        return DefWindowProcW(h, m, w, l);
    }
    void Listen(HANDLE ready)
    {
        WNDCLASSW c{ 0, ListenerProc, 0, 0, g_instance, nullptr, nullptr, nullptr, nullptr, L"KosClip.Listener" };
        RegisterClassW(&c);
        g_listener = CreateWindowExW(0, c.lpszClassName, nullptr, 0, 0, 0, 0, 0, HWND_MESSAGE, nullptr, g_instance, nullptr);
        if (g_listener) AddClipboardFormatListener(g_listener);
        SetEvent(ready);
        MSG m;
        while (GetMessageW(&m, nullptr, 0, 0) > 0) DispatchMessageW(&m);
    }

    // ---------- pictures (their own threads, never the window's while it is open) ----------
    com_ptr<IWICBitmapSource> Decode(IWICImagingFactory* wic, const Bytes& file, const GUID& format, int maxW = 0, int maxH = 0)
    {
        com_ptr<IWICStream> stream; com_ptr<IWICBitmapDecoder> decoder; com_ptr<IWICBitmapFrameDecode> frame; com_ptr<IWICFormatConverter> converter;
        UINT w = 0, h = 0;
        // Windows' own PNG and BMP decoders by name: left to choose, it would hand what any program copied to any codec installed.
        const bool png = file.size() > sizeof PngSignature && memcmp(file.data(), PngSignature, sizeof PngSignature) == 0;
        if (!png && (file.size() < 2 || file[0] != 'B' || file[1] != 'M')) return nullptr;
        if (FAILED(wic->CreateStream(stream.put())) || FAILED(stream->InitializeFromMemory(const_cast<BYTE*>(file.data()), static_cast<DWORD>(file.size())))
            || FAILED(CoCreateInstance(png ? CLSID_WICPngDecoder : CLSID_WICBmpDecoder, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(decoder.put()))) || FAILED(decoder->Initialize(stream.get(), WICDecodeMetadataCacheOnDemand)) || FAILED(decoder->GetFrame(0, frame.put()))
            || FAILED(frame->GetSize(&w, &h)) || !w || !h || w > 32768 || h > 32768) return nullptr;
        com_ptr<IWICBitmapSource> source = frame.as<IWICBitmapSource>();
        const double scale = maxW ? std::min({ 1.0, static_cast<double>(maxW) / w, static_cast<double>(maxH) / h }) : 1.0;
        if (FAILED(wic->CreateFormatConverter(converter.put())) || FAILED(converter->Initialize(source.get(), format, WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeCustom))) return nullptr;
        source = converter.as<IWICBitmapSource>();
        if (scale < 1)
        {
            com_ptr<IWICBitmapScaler> scaler;
            if (FAILED(wic->CreateBitmapScaler(scaler.put())) || FAILED(scaler->Initialize(source.get(), std::max(1u, static_cast<UINT>(w * scale)), std::max(1u, static_cast<UINT>(h * scale)), WICBitmapInterpolationModeFant))) return nullptr;
            source = scaler.as<IWICBitmapSource>();
        }
        return source;
    }
    bool Pixels(IWICBitmapSource* source, Bytes& out, int& w, int& h)
    {
        UINT cx = 0, cy = 0;
        if (!source || FAILED(source->GetSize(&cx, &cy)) || static_cast<uint64_t>(cx) * cy > 256ull << 20) return false;
        out.resize(static_cast<size_t>(cx) * cy * 4);
        w = static_cast<int>(cx); h = static_cast<int>(cy);
        return SUCCEEDED(source->CopyPixels(nullptr, cx * 4, static_cast<UINT>(out.size()), out.data()));
    }

    struct Picture { uint64_t Id = 0; std::weak_ptr<const Bytes> From; std::shared_ptr<const Bytes> Raw; Bytes Png, Thumb; int W = 0, H = 0, ThumbW = 0, ThumbH = 0; };
    std::mutex g_picturesLock;
    std::deque<Picture> g_toMake; // only From: what left the list meanwhile (deleted, cleared, over a limit) is let go at once
    std::vector<Picture> g_made;
    bool g_making; // under g_picturesLock

    bool GameRunning()
    {
        QUERY_USER_NOTIFICATION_STATE s;
        return SUCCEEDED(SHQueryUserNotificationState(&s)) && (s == QUNS_RUNNING_D3D_FULL_SCREEN || s == QUNS_BUSY);
    }

    void Make(IWICImagingFactory* wic, Picture& p)
    {
        static const uint8_t signature[] = { 0x89, 'P', 'N', 'G' };
        auto thumb = Decode(wic, *p.Raw, GUID_WICPixelFormat32bppPBGRA, 192, 120);
        if (!Pixels(thumb.get(), p.Thumb, p.ThumbW, p.ThumbH)) return;
        const auto whole = Decode(wic, *p.Raw, GUID_WICPixelFormat32bppBGRA);
        UINT w = 0, h = 0;
        if (!whole || FAILED(whole->GetSize(&w, &h))) return;
        p.W = static_cast<int>(w); p.H = static_cast<int>(h);
        if (memcmp(p.Raw->data(), signature, sizeof signature) == 0) { p.Png = *p.Raw; return; }
        com_ptr<IStream> to; com_ptr<IWICBitmapEncoder> encoder; com_ptr<IWICBitmapFrameEncode> frame;
        WICPixelFormatGUID format = GUID_WICPixelFormat24bppBGR; // a copied bitmap has no transparency to keep
        STATSTG size{}; ULONG read = 0;
        com_ptr<IWICFormatConverter> opaque;
        if (FAILED(CreateStreamOnHGlobal(nullptr, TRUE, to.put())) || FAILED(wic->CreateEncoder(GUID_ContainerFormatPng, nullptr, encoder.put())) || FAILED(encoder->Initialize(to.get(), WICBitmapEncoderNoCache))
            || FAILED(encoder->CreateNewFrame(frame.put(), nullptr)) || FAILED(frame->Initialize(nullptr)) || FAILED(frame->SetSize(w, h)) || FAILED(frame->SetPixelFormat(&format))
            || FAILED(wic->CreateFormatConverter(opaque.put())) || FAILED(opaque->Initialize(whole.get(), format, WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeCustom))
            || FAILED(frame->WriteSource(opaque.get(), nullptr)) || FAILED(frame->Commit()) || FAILED(encoder->Commit())
            || FAILED(to->Stat(&size, STATFLAG_NONAME)) || FAILED(to->Seek({}, STREAM_SEEK_SET, nullptr))) return;
        p.Png.resize(static_cast<size_t>(size.cbSize.QuadPart));
        if (FAILED(to->Read(p.Png.data(), static_cast<ULONG>(p.Png.size()), &read)) || read != p.Png.size()) p.Png.clear();
    }

    /// Lives while there are pictures to make.
    void MakePictures()
    {
        SetThreadPriority(GetCurrentThread(), THREAD_MODE_BACKGROUND_BEGIN);
        winrt::init_apartment();
        {
            com_ptr<IWICImagingFactory> wic;
            CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(wic.put()));
            for (;;)
            {
                Picture p;
                size_t waiting = 0;
                {
                    std::lock_guard g(g_picturesLock);
                    if (g_toMake.empty()) { g_making = false; break; }
                    for (const auto& w : g_toMake) if (const auto raw = w.From.lock()) waiting += raw->size();
                }
                // During a game they wait as they came, unless they already hold too much memory.
                if (waiting <= MaxPending && GameRunning()) { Sleep(3000); continue; }
                { std::lock_guard g(g_picturesLock); p = std::move(g_toMake.front()); g_toMake.pop_front(); }
                if (!(p.Raw = p.From.lock())) continue;
                try { if (wic) Make(wic.get(), p); } catch (const std::bad_alloc&) { p.Png.clear(); }
                p.Raw = nullptr;
                { std::lock_guard g(g_picturesLock); g_made.push_back(std::move(p)); }
                PostMessageW(g_window, WmPicture, 0, 0);
            }
        }
        winrt::uninit_apartment();
    }
    void QueuePicture(const ItemPtr& item)
    {
        std::lock_guard g(g_picturesLock);
        Picture p; p.Id = item->Id; p.From = item->Raw;
        g_toMake.push_back(std::move(p));
        if (!g_making) { std::thread(MakePictures).detach(); g_making = true; } // no thread: with the next picture
    }

    // ---------- the window: what it shows ----------
    const float Wide = 400, High = 520, Margin = 16, Radius = 12, ListTop = 96, FootH = 38;
    const float RowText = 54, RowImage = 92;
    std::wstring g_query;
    Filter g_filter = Filter::All;
    std::vector<ItemPtr> g_view;
    std::vector<float> g_tops;   // of each row, in the list
    float g_length = 0;
    int g_selected = 0;
    KosStart::RowMotion g_rows;
    Glide g_mark, g_scroll;      // the selected row's background, and how far the list is scrolled
    bool g_animate, g_sixty;
    float g_scale = 1;
    POINT g_at{}; SIZE g_size{};
    double g_openedAt; bool g_opening;
    POINT g_mouse{};             // where the mouse was last seen
    HWND g_target;               // the program behind, which gets the item
    std::wstring g_message;      // the foot's, until the next key
    ItemPtr g_preview; float g_previewScroll = 0; Bytes g_previewPixels; int g_previewW = 0, g_previewH = 0;
    std::mutex g_previewLock; uint64_t g_previewId = 0; Bytes g_previewMade; int g_madeW = 0, g_madeH = 0;
    enum class Act { None, Row, Pin, Delete, Tab, Clear, Menu };
    struct Hit { D2D1_RECT_F Box; Act What; int Index; };
    std::vector<Hit> g_hits;
    Hit g_hover{ {}, Act::None, 0 };
    Colors g_colors = ColorsOf(nullptr, nullptr, 0);
    bool Visible() { return g_window && IsWindowVisible(g_window); }
    float ListH() { return High - ListTop - FootH; }

    // ---------- drawing ----------
    com_ptr<ID2D1Factory> g_d2d;
    com_ptr<IDWriteFactory> g_dw;
    com_ptr<ID2D1DCRenderTarget> g_rt;
    com_ptr<ID2D1SolidColorBrush> g_brush;
    com_ptr<IDWriteTextFormat> g_normal, g_small, g_bold, g_glyph, g_wrap;
    HDC g_dc; HBITMAP g_dib;
    std::map<uint64_t, com_ptr<ID2D1Bitmap>> g_drawn; // each row's picture, made when it is first seen

    com_ptr<IDWriteTextFormat> Format(const wchar_t* family, float size, DWRITE_FONT_WEIGHT weight)
    {
        com_ptr<IDWriteTextFormat> f;
        if (FAILED(g_dw->CreateTextFormat(family, nullptr, weight, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL, size, L"en-us", f.put()))) return f;
        f->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);
        f->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
        const DWRITE_TRIMMING trim{ DWRITE_TRIMMING_GRANULARITY_CHARACTER };
        com_ptr<IDWriteInlineObject> dots;
        g_dw->CreateEllipsisTrimmingSign(f.get(), dots.put());
        f->SetTrimming(&trim, dots.get());
        return f;
    }

    bool EnsureTarget()
    {
        if (g_rt) return true;
        if (!g_d2d && FAILED(D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, g_d2d.put()))) return false;
        if (!g_dw && FAILED(DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory), reinterpret_cast<IUnknown**>(g_dw.put())))) return false;
        if (!g_normal)
        {
            com_ptr<IDWriteFontCollection> fonts; UINT32 index; BOOL text = FALSE, icons = FALSE;
            if (SUCCEEDED(g_dw->GetSystemFontCollection(fonts.put()))) { fonts->FindFamilyName(L"Segoe UI Variable Text", &index, &text); fonts->FindFamilyName(L"Segoe Fluent Icons", &index, &icons); }
            const wchar_t* family = text ? L"Segoe UI Variable Text" : L"Segoe UI";
            g_normal = Format(family, 14, DWRITE_FONT_WEIGHT_REGULAR);
            g_small = Format(family, 12, DWRITE_FONT_WEIGHT_REGULAR);
            g_bold = Format(family, 12, DWRITE_FONT_WEIGHT_BOLD);
            g_wrap = Format(family, 13, DWRITE_FONT_WEIGHT_REGULAR);
            g_glyph = Format(icons ? L"Segoe Fluent Icons" : L"Segoe MDL2 Assets", 16, DWRITE_FONT_WEIGHT_REGULAR);
            if (!g_normal || !g_small || !g_bold || !g_wrap || !g_glyph) { g_normal = nullptr; return false; }
            g_glyph->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER);
            g_wrap->SetWordWrapping(DWRITE_WORD_WRAPPING_EMERGENCY_BREAK);
            g_wrap->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_NEAR);
        }
        const auto props = D2D1::RenderTargetProperties(D2D1_RENDER_TARGET_TYPE_SOFTWARE, D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED));
        if (FAILED(g_d2d->CreateDCRenderTarget(&props, g_rt.put()))) return false;
        g_rt->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
        g_rt->CreateSolidColorBrush(D2D1::ColorF(0), g_brush.put());
        return g_brush != nullptr;
    }
    /// The window's bitmap, as large as it with its shadow.
    bool Surface()
    {
        if (!g_dc) g_dc = CreateCompatibleDC(nullptr);
        BITMAP have{};
        if (g_dib && GetObjectW(g_dib, sizeof have, &have) && have.bmWidth == g_size.cx && have.bmHeight == g_size.cy) return true;
        const BITMAPINFO bi{ { sizeof(BITMAPINFOHEADER), g_size.cx, -g_size.cy, 1, 32, BI_RGB } };
        void* bits = nullptr;
        const auto dib = CreateDIBSection(g_dc, &bi, DIB_RGB_COLORS, &bits, nullptr, 0);
        if (!dib) return false;
        SelectObject(g_dc, dib);
        if (g_dib) DeleteObject(g_dib);
        g_dib = dib;
        return true;
    }
    void DropDrawing()
    {
        g_drawn.clear();
        g_brush = nullptr; g_rt = nullptr;
        if (g_dc) DeleteDC(g_dc); // lets go of the bitmap
        if (g_dib) DeleteObject(g_dib);
        g_dc = nullptr; g_dib = nullptr;
        // The fonts' and Direct2D's own caches too: most of what a closed window would hold. The next opening makes them again in a few ms.
        g_normal = g_small = g_bold = g_glyph = g_wrap = nullptr;
        g_dw = nullptr; g_d2d = nullptr;
    }

    void Fill(ID2D1RenderTarget* rt, const D2D1_RECT_F& r, unsigned color, float radius = 0, float opacity = 1)
    {
        g_brush->SetColor(D2D1::ColorF(color, opacity));
        if (radius > 0) rt->FillRoundedRectangle(D2D1::RoundedRect(r, radius, radius), g_brush.get());
        else rt->FillRectangle(r, g_brush.get());
    }
    void Write(ID2D1RenderTarget* rt, const std::wstring& text, const D2D1_RECT_F& r, IDWriteTextFormat* f, unsigned color, DWRITE_TEXT_ALIGNMENT align = DWRITE_TEXT_ALIGNMENT_LEADING)
    {
        if (r.right <= r.left || text.empty()) return;
        f->SetTextAlignment(align);
        g_brush->SetColor(D2D1::ColorF(color));
        rt->DrawText(text.c_str(), static_cast<UINT32>(text.size()), f, r, g_brush.get(), D2D1_DRAW_TEXT_OPTIONS_CLIP | D2D1_DRAW_TEXT_OPTIONS_ENABLE_COLOR_FONT);
    }
    void Icon(ID2D1RenderTarget* rt, wchar_t glyph, const D2D1_RECT_F& r, unsigned color) { Write(rt, std::wstring(1, glyph), r, g_glyph.get(), color, DWRITE_TEXT_ALIGNMENT_CENTER); }
    float WidthOf(const std::wstring& text, IDWriteTextFormat* f)
    {
        com_ptr<IDWriteTextLayout> layout; DWRITE_TEXT_METRICS m{};
        f->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_LEADING);
        if (SUCCEEDED(g_dw->CreateTextLayout(text.c_str(), static_cast<UINT32>(text.size()), f, 4000, 40, layout.put()))) layout->GetMetrics(&m);
        return m.widthIncludingTrailingWhitespace;
    }
    std::wstring Say(const wchar_t* format, ...)
    {
        wchar_t s[512]; va_list args; va_start(args, format); _vsnwprintf_s(s, _TRUNCATE, format, args); va_end(args);
        return s;
    }

    std::wstring Age(uint64_t time)
    {
        FILETIME t; GetSystemTimeAsFileTime(&t);
        const uint64_t now = static_cast<uint64_t>(t.dwHighDateTime) << 32 | t.dwLowDateTime;
        const auto minutes = static_cast<int>(now > time ? (now - time) / 600000000ull : 0);
        return minutes < 1 ? Text::Now() : minutes < 60 ? Say(Text::Minutes(), minutes) : minutes < 1440 ? Say(Text::Hours(), minutes / 60) : Say(Text::Days(), minutes / 1440);
    }
    std::wstring NameOf(const Item& i)
    {
        if (i.What == Kind::Image) return i.Width ? Say(L"%d \u00D7 %d", i.Width, i.Height) : Text::Image();
        if (i.What != Kind::Files) return i.Line;
        const auto first = i.Text.substr(0, i.Text.find(L'\n'));
        const auto name = first.substr(first.find_last_of(L'\\') + 1);
        const auto more = static_cast<int>(std::count(i.Text.begin(), i.Text.end(), L'\n'));
        return more ? Say(Text::MoreFiles(), name.substr(0, 200).c_str(), more) : name;
    }
    float RowHeight(const Item& i) { return i.What == Kind::Image ? RowImage : RowText; }

    /// A row's picture (its text, thumbnail and glyph, not its background): made once, then only put in place at each frame.
    ID2D1Bitmap* DrawnRow(const Item& i, bool selected)
    {
        const uint64_t key = i.Id * 2 + (selected ? 1 : 0);
        if (const auto at = g_drawn.find(key); at != g_drawn.end()) return at->second.get();
        auto& to = g_drawn[key];
        com_ptr<ID2D1BitmapRenderTarget> rt;
        const float w = Wide - 16, h = RowHeight(i);
        if (FAILED(g_rt->CreateCompatibleRenderTarget({ w, h }, rt.put()))) return nullptr;
        rt->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
        const unsigned text = selected ? g_colors.SelectedText : g_colors.Text, faint = selected ? g_colors.SelectedFaint : g_colors.Faint;
        rt->BeginDraw();
        rt->Clear(D2D1::ColorF(0, 0));
        float left = 44;
        const D2D1_RECT_F mark{ 12, h / 2 - 12, 36, h / 2 + 12 };
        unsigned color;
        if (i.What == Kind::Image)
        {
            const D2D1_RECT_F box{ 10, 8, 122, h - 8 };
            left = 134;
            com_ptr<ID2D1Bitmap> thumb;
            if (!i.Thumb.empty()) rt->CreateBitmap({ static_cast<UINT32>(i.ThumbW), static_cast<UINT32>(i.ThumbH) }, i.Thumb.data(), static_cast<UINT32>(i.ThumbW) * 4, D2D1::BitmapProperties(rt->GetPixelFormat()), thumb.put());
            if (thumb)
            {
                const float s = std::min((box.right - box.left) / i.ThumbW, (box.bottom - box.top) / i.ThumbH), tw = i.ThumbW * s, th = i.ThumbH * s, cx = (box.left + box.right) / 2, cy = h / 2;
                rt->DrawBitmap(thumb.get(), D2D1_RECT_F{ cx - tw / 2, cy - th / 2, cx + tw / 2, cy + th / 2 });
            }
            else { Fill(rt.get(), box, g_colors.Raised, 6); Icon(rt.get(), 0xEB9F, box, faint); }
        }
        else if (ColorOf(i.Text, color))
        {
            Fill(rt.get(), mark, g_colors.Faint, 6);
            Fill(rt.get(), { mark.left + 1, mark.top + 1, mark.right - 1, mark.bottom - 1 }, color, 5);
        }
        else Icon(rt.get(), i.What == Kind::Link ? 0xE71B : i.What == Kind::Files ? 0xE8B7 : 0xE8C1, mark, faint);
        const float top = h / 2 - 19;
        Write(rt.get(), NameOf(i), { left, top, w - 66, top + 20 }, g_normal.get(), text);
        Write(rt.get(), (i.App.empty() ? L"" : i.App + L" \u00B7 ") + Age(i.Time), { left, top + 20, w - 66, top + 38 }, g_small.get(), faint);
        if (FAILED(rt->EndDraw()) || FAILED(rt->GetBitmap(to.put()))) to = nullptr;
        return to.get();
    }

    bool Over(Act what, int index) { return g_hover.What == what && g_hover.Index == index; }
    void Shadow(const D2D1_RECT_F& body)
    {
        for (int i = 8; i >= 1; i--)
        {
            const float e = i * 1.5f;
            Fill(g_rt.get(), { body.left - e, body.top - e + 2, body.right + e, body.bottom + e + 2 }, 0, Radius + e, 0.045f);
        }
    }

    void DrawList(double now)
    {
        const D2D1_RECT_F area{ 0, ListTop, Wide, ListTop + ListH() };
        g_rt->PushAxisAlignedClip(area, D2D1_ANTIALIAS_MODE_ALIASED);
        const float scroll = GlideAt(g_scroll, now), origin = ListTop - scroll;
        const auto snap = [](float v) { return std::round(v * g_scale) / g_scale; }; // whole pixels: a row's text stays sharp while it moves
        if (g_view.empty())
            Write(g_rt.get(), g_query.empty() && g_filter == Filter::All ? Text::Empty() : Text::NoResults(), { 16, ListTop + 20, Wide - 16, ListTop + 60 }, g_normal.get(), g_colors.Faint, DWRITE_TEXT_ALIGNMENT_CENTER);
        else
        {
            const float y = snap(origin + GlideAt(g_mark, now));
            Fill(g_rt.get(), { 8, y, Wide - 8, y + RowHeight(*g_view[g_selected]) - 2 }, g_colors.Selected, 8);
        }
        for (const auto& row : g_rows.Rows)
        {
            const float y = snap(origin + GlideAt(row.Y, now)), alpha = GlideAt(row.Alpha, now);
            if (y > area.bottom || y + RowImage < area.top || alpha <= 0.01f) continue;
            const auto at = std::find_if(g_view.begin(), g_view.end(), [&](const ItemPtr& i) { return i->Id == row.Id; });
            const auto item = at != g_view.end() ? *at : g_history.Find(row.Id); // a row that left: its picture is already made
            const int index = at != g_view.end() ? static_cast<int>(at - g_view.begin()) : -1;
            const bool selected = index == g_selected && index >= 0;
            ID2D1Bitmap* picture = nullptr;
            if (item) picture = DrawnRow(*item, selected);
            else if (const auto old = g_drawn.find(row.Id * 2); old != g_drawn.end()) picture = old->second.get();
            else if (const auto was = g_drawn.find(row.Id * 2 + 1); was != g_drawn.end()) picture = was->second.get();
            if (picture)
            {
                const auto size = picture->GetSize();
                g_rt->DrawBitmap(picture, D2D1_RECT_F{ 8, y, 8 + size.width, y + size.height }, alpha, D2D1_BITMAP_INTERPOLATION_MODE_NEAREST_NEIGHBOR);
            }
            if (!item || index < 0) continue;
            const float h = RowHeight(*item), mid = y + h / 2 - 1;
            const D2D1_RECT_F pin{ Wide - 74, mid - 15, Wide - 44, mid + 15 }, bin{ Wide - 44, mid - 15, Wide - 14, mid + 15 };
            const unsigned faint = selected ? g_colors.SelectedFaint : g_colors.Faint, text = selected ? g_colors.SelectedText : g_colors.Text;
            if (selected)
            {
                Icon(g_rt.get(), item->Pinned ? 0xE77A : 0xE718, pin, Over(Act::Pin, index) ? text : faint);
                Icon(g_rt.get(), 0xE74D, bin, Over(Act::Delete, index) ? text : faint);
            }
            else
            {
                if (item->Pinned) Icon(g_rt.get(), 0xE840, pin, faint);
                if (index < 9) Write(g_rt.get(), std::to_wstring(index + 1), bin, g_small.get(), faint, DWRITE_TEXT_ALIGNMENT_CENTER);
            }
            const float top = std::max(y, area.top), bottom = std::min(y + h, area.bottom);
            if (bottom <= top) continue;
            g_hits.push_back({ { 8, top, Wide - 8, bottom }, Act::Row, index });
            if (pin.top >= area.top && pin.bottom <= area.bottom && selected) { g_hits.push_back({ pin, Act::Pin, index }); g_hits.push_back({ bin, Act::Delete, index }); }
        }
        if (g_length > ListH())
        {
            const float bar = std::max(24.0f, ListH() * ListH() / g_length), y = ListTop + (ListH() - bar) * scroll / (g_length - ListH());
            Fill(g_rt.get(), { Wide - 5, y, Wide - 2, y + bar }, g_colors.Faint, 1.5f, 0.6f);
        }
        g_rt->PopAxisAlignedClip();
    }

    /// Space: the selected item whole.
    void DrawPreview()
    {
        const D2D1_RECT_F area{ 16, ListTop, Wide - 16, ListTop + ListH() - 8 };
        g_rt->PushAxisAlignedClip(area, D2D1_ANTIALIAS_MODE_ALIASED);
        const Item& i = *g_preview;
        if (i.What == Kind::Image)
        {
            const bool full = !g_previewPixels.empty();
            const auto& pixels = full ? g_previewPixels : i.Thumb;
            const int w = full ? g_previewW : i.ThumbW, h = full ? g_previewH : i.ThumbH;
            com_ptr<ID2D1Bitmap> b;
            if (!pixels.empty()) g_rt->CreateBitmap({ static_cast<UINT32>(w), static_cast<UINT32>(h) }, pixels.data(), static_cast<UINT32>(w) * 4, D2D1::BitmapProperties(g_rt->GetPixelFormat()), b.put());
            if (b)
            {
                const float iw = static_cast<float>(i.Width) / g_scale, ih = static_cast<float>(i.Height) / g_scale, s = std::min({ 1.0f, (area.right - area.left) / iw, (area.bottom - area.top) / ih });
                const float cx = (area.left + area.right) / 2, cy = (area.top + area.bottom) / 2;
                g_rt->DrawBitmap(b.get(), D2D1_RECT_F{ cx - iw * s / 2, cy - ih * s / 2, cx + iw * s / 2, cy + ih * s / 2 });
            }
        }
        else
        {
            const auto text = i.Text.substr(0, 20000); // shortcut: a longer text is shown up to here; page it if someone needs the rest
            com_ptr<IDWriteTextLayout> layout; DWRITE_TEXT_METRICS m{};
            g_wrap->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_LEADING);
            if (SUCCEEDED(g_dw->CreateTextLayout(text.c_str(), static_cast<UINT32>(text.size()), g_wrap.get(), area.right - area.left, 100000, layout.put())))
            {
                layout->SetTrimming(nullptr, nullptr);
                layout->GetMetrics(&m);
                g_previewScroll = std::clamp(g_previewScroll, 0.0f, std::max(0.0f, m.height - (area.bottom - area.top)));
                g_brush->SetColor(D2D1::ColorF(g_colors.Text));
                g_rt->DrawTextLayout({ area.left, area.top - g_previewScroll }, layout.get(), g_brush.get(), D2D1_DRAW_TEXT_OPTIONS_ENABLE_COLOR_FONT);
            }
        }
        g_rt->PopAxisAlignedClip();
    }

    const Text::Pair* const Tabs[] = { &Text::All, &Text::Texts, &Text::Images, &Text::Links, &Text::Files };
    bool g_caret = true;

    void Paint()
    {
        if (!Surface() || !EnsureTarget()) return;
        const RECT whole{ 0, 0, g_size.cx, g_size.cy };
        if (FAILED(g_rt->BindDC(g_dc, &whole))) return;
        const double now = Now();
        g_rt->SetDpi(96 * g_scale, 96 * g_scale);
        g_hits.clear();
        g_rt->BeginDraw();
        g_rt->Clear(D2D1::ColorF(0, 0));
        g_rt->SetTransform(D2D1::Matrix3x2F::Translation(Margin, Margin));
        const D2D1_RECT_F body{ 0, 0, Wide, High };
        Shadow(body);
        Fill(g_rt.get(), body, g_colors.Border, Radius);
        Fill(g_rt.get(), { 1, 1, Wide - 1, High - 1 }, g_colors.Back, Radius - 1);

        Fill(g_rt.get(), { 12, 12, Wide - 12, 52 }, g_colors.Raised, 10);
        Icon(g_rt.get(), 0xE721, { 20, 12, 44, 52 }, g_colors.Faint);
        const float textLeft = 52, room = Wide - 24 - textLeft;
        const float width = g_query.empty() ? 0 : WidthOf(g_query, g_normal.get()), shift = std::max(0.0f, width - room + 2); // the end of a long query stays in sight
        g_rt->PushAxisAlignedClip({ textLeft - 1, 12, textLeft + room + 2, 52 }, D2D1_ANTIALIAS_MODE_ALIASED);
        if (g_query.empty()) Write(g_rt.get(), Text::Search(), { textLeft + 3, 12, textLeft + room, 52 }, g_normal.get(), g_colors.Faint);
        else Write(g_rt.get(), g_query, { textLeft - shift, 12, textLeft - shift + width + 4, 52 }, g_normal.get(), g_colors.Text);
        if (g_caret) Fill(g_rt.get(), { textLeft - shift + width, 23, textLeft - shift + width + 1, 41 }, g_colors.Text);
        g_rt->PopAxisAlignedClip();

        float x = 12;
        for (int t = 0; t < 5; t++)
        {
            const std::wstring name = (*Tabs[t])();
            const float w = WidthOf(name, g_bold.get()) + 20;
            const D2D1_RECT_F r{ x, 60, x + w, 86 };
            const bool on = static_cast<int>(g_filter) == t;
            if (on || Over(Act::Tab, t)) Fill(g_rt.get(), r, on ? g_colors.Selected : g_colors.Raised, 6);
            Write(g_rt.get(), name, r, on ? g_bold.get() : g_small.get(), on ? g_colors.SelectedText : g_colors.Faint, DWRITE_TEXT_ALIGNMENT_CENTER);
            g_hits.push_back({ r, Act::Tab, t });
            x += w + 4;
        }

        if (g_preview) DrawPreview(); else DrawList(now);

        const float foot = High - FootH;
        Fill(g_rt.get(), { 12, foot, Wide - 12, foot + 1 }, g_colors.Border);
        const std::wstring clear = Text::Clear();
        const float cw = WidthOf(clear, g_small.get()) + 16;
        const D2D1_RECT_F menu{ Wide - 42, foot + 5, Wide - 12, High - 5 }, clearBox{ menu.left - 4 - cw, foot + 6, menu.left - 4, High - 6 };
        if (!g_message.empty()) Write(g_rt.get(), g_message, { 16, foot, Wide - 12, High }, g_small.get(), g_colors.Text);
        else
        {
            const auto n = static_cast<int>(g_history.Items().size());
            Write(g_rt.get(), Paused() ? std::wstring(Text::Paused()) : n == 1 ? std::wstring(Text::One()) : Say(Text::Count(), n), { 16, foot, clearBox.left, High }, g_small.get(), Paused() ? g_colors.Text : g_colors.Faint);
            if (Over(Act::Clear, 0)) Fill(g_rt.get(), clearBox, g_colors.Raised, 6);
            Write(g_rt.get(), clear, clearBox, g_small.get(), Over(Act::Clear, 0) ? g_colors.Text : g_colors.Faint, DWRITE_TEXT_ALIGNMENT_CENTER);
            if (Over(Act::Menu, 0)) Fill(g_rt.get(), menu, g_colors.Raised, 6);
            Icon(g_rt.get(), 0xE712, menu, Over(Act::Menu, 0) ? g_colors.Text : g_colors.Faint);
            g_hits.push_back({ clearBox, Act::Clear, 0 });
            g_hits.push_back({ menu, Act::Menu, 0 });
        }
        g_rt->SetTransform(D2D1::Matrix3x2F::Identity());
        if (g_rt->EndDraw() == D2DERR_RECREATE_TARGET) { g_drawn.clear(); g_brush = nullptr; g_rt = nullptr; return; }

        // Opening: the same 120 ms as KOS Start's menu, seen and usable from the first frame.
        const float t = g_opening ? std::clamp(static_cast<float>((now - g_openedAt) / 120), 0.0f, 1.0f) : 1.0f, e = 1 - (1 - t) * (1 - t) * (1 - t);
        if (t >= 1) g_opening = false;
        POINT from{}, at{ g_at.x, g_at.y + static_cast<LONG>(10 * (1 - e) * g_scale) };
        BLENDFUNCTION blend{ AC_SRC_OVER, 0, static_cast<BYTE>((0.35f + 0.65f * e) * 255), AC_SRC_ALPHA };
        UpdateLayeredWindow(g_window, nullptr, &at, &g_size, g_dc, &from, 0, &blend, ULW_ALPHA);
    }
    bool g_dirty;
    void Redraw() { g_dirty = true; }
    bool Moving(double now) { return g_opening || GlideBusy(g_mark, now) || GlideBusy(g_scroll, now) || g_rows.Busy(now); }

    // ---------- the list ----------
    void Select(int index, bool glide = true)
    {
        if (g_view.empty()) { g_selected = 0; return; }
        g_selected = std::clamp(index, 0, static_cast<int>(g_view.size()) - 1);
        const double now = Now();
        const float ms = g_animate && glide ? 120.0f : 0.0f, top = g_tops[g_selected], bottom = top + RowHeight(*g_view[g_selected]);
        GlideTo(g_mark, top, now, ms);
        const float to = std::clamp(g_scroll.To, bottom - ListH(), top);
        GlideTo(g_scroll, std::clamp(to, 0.0f, std::max(0.0f, g_length - ListH())), now, ms);
        Redraw();
    }
    /// The list again, for another query, filter or history; the selection stays with its item when keep.
    void Refresh(bool keep, bool glide = true)
    {
        const uint64_t selected = keep && g_selected < static_cast<int>(g_view.size()) ? g_view[g_selected]->Id : 0;
        const int was = g_selected;
        g_view = g_history.View(g_query, g_filter);
        g_tops.clear();
        g_length = 0;
        std::vector<std::pair<uint64_t, float>> rows;
        for (const auto& i : g_view) { g_tops.push_back(g_length); rows.push_back({ i->Id, g_length }); g_length += RowHeight(*i); }
        g_rows.Set(rows, Now(), g_animate && glide ? 160.0f : 0.0f);
        const auto at = std::find_if(g_view.begin(), g_view.end(), [&](const ItemPtr& i) { return i->Id == selected; });
        Select(at != g_view.end() ? static_cast<int>(at - g_view.begin()) : keep ? was : 0, glide);
        Redraw();
    }

    void ClosePreview() { g_preview = nullptr; g_previewPixels.clear(); g_previewPixels.shrink_to_fit(); g_previewScroll = 0; std::lock_guard g(g_previewLock); g_previewId = 0; g_previewMade = {}; Redraw(); }
    void OpenPreview()
    {
        if (g_view.empty()) return;
        ClosePreview();
        g_preview = g_view[g_selected];
        if (g_preview->What != Kind::Image || g_preview->Png.empty()) return;
        { std::lock_guard g(g_previewLock); g_previewId = g_preview->Id; }
        const int w = static_cast<int>((Wide - 32) * g_scale), h = static_cast<int>(ListH() * g_scale);
        std::thread([item = g_preview, w, h]
        {
            winrt::init_apartment();
            try
            {
                com_ptr<IWICImagingFactory> wic; Bytes pixels; int pw = 0, ph = 0;
                CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(wic.put()));
                if (wic && Pixels(Decode(wic.get(), item->Png, GUID_WICPixelFormat32bppPBGRA, w, h).get(), pixels, pw, ph))
                {
                    std::lock_guard g(g_previewLock);
                    if (g_previewId == item->Id) { g_previewMade = std::move(pixels); g_madeW = pw; g_madeH = ph; PostMessageW(g_window, WmPreview, 0, 0); }
                }
            }
            catch (const std::bad_alloc&) {} // the thumbnail stays
            winrt::uninit_apartment();
        }).detach();
    }

    // ---------- opening and closing ----------
    HWINEVENTHOOK g_menuHook;
    void CALLBACK MenuEnded(HWINEVENTHOOK, DWORD, HWND, LONG, LONG, DWORD, DWORD) { PostMessageW(g_window, WmMenuEnded, 0, 0); }
    void Hide()
    {
        if (g_menuHook) { UnhookWinEvent(g_menuHook); g_menuHook = nullptr; }
        KillTimer(g_window, CaretTimer);
        KillTimer(g_window, FocusTimer);
        ClosePreview();
        ShowWindow(g_window, SW_HIDE);
        g_view.clear(); g_view.shrink_to_fit(); g_rows.Rows.clear(); g_query.clear(); g_message.clear();
        g_hover = { {}, Act::None, 0 };
        g_dirty = g_opening = false;
        DropDrawing();
        HeapCompact(GetProcessHeap(), 0);
    }

    /// The text caret of the program behind, in screen pixels; else the mouse.
    RECT Anchor(HWND front)
    {
        GUITHREADINFO g{ sizeof g };
        const DWORD thread = GetWindowThreadProcessId(front, nullptr);
        if (front && !IsHungAppWindow(front) && GetGUIThreadInfo(thread, &g))
        {
            RECT r = g.rcCaret;
            if (g.hwndCaret && r.bottom > r.top) { MapWindowPoints(g.hwndCaret, nullptr, reinterpret_cast<POINT*>(&r), 2); return r; }
            // Programs that draw their own caret tell it to accessibility (browsers and what is made of them).
            com_ptr<IAccessible> caret; LONG x = 0, y = 0, w = 0, h = 0; VARIANT self; self.vt = VT_I4; self.lVal = CHILDID_SELF;
            DWORD_PTR answered;
            if (g.hwndFocus && SendMessageTimeoutW(g.hwndFocus, WM_NULL, 0, 0, SMTO_ABORTIFHUNG, 15, &answered)
                && SUCCEEDED(AccessibleObjectFromWindow(g.hwndFocus, static_cast<DWORD>(OBJID_CARET), IID_PPV_ARGS(caret.put()))) && caret
                && SUCCEEDED(caret->accLocation(&x, &y, &w, &h, self)) && h > 0 && (x || y)) return { x, y, x + w, y + h };
        }
        POINT p; GetCursorPos(&p);
        return { p.x, p.y, p.x, p.y };
    }

    std::wstring ReadString(const wchar_t* key, const wchar_t* name)
    {
        wchar_t v[64]; DWORD size = sizeof v;
        return RegGetValueW(HKEY_CURRENT_USER, key, name, RRF_RT_REG_SZ, nullptr, v, &size) == ERROR_SUCCESS ? v : L"";
    }
    std::wstring ReadUtf8(const std::wstring& path)
    {
        auto bytes = ReadFileBytes(path, 1 << 20);
        const size_t skip = bytes.size() >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        const auto p = reinterpret_cast<const char*>(bytes.data()) + skip; const int size = static_cast<int>(bytes.size() - skip);
        std::wstring s(size > 0 ? MultiByteToWideChar(CP_UTF8, 0, p, size, nullptr, 0) : 0, L'\0');
        if (!s.empty()) MultiByteToWideChar(CP_UTF8, 0, p, size, s.data(), static_cast<int>(s.size()));
        return s;
    }
    /// What the user chose elsewhere in KOS: the language, the colors, and KOS Start's animations with their rate.
    void ReadLook()
    {
        const wchar_t theme[] = L"Software\\TheKOS\\Theme";
        Text::Portuguese = ReadString(L"Software\\TheKOS", L"Language") == L"pt-BR";
        const auto back = ReadString(theme, L"Background"), chosen = ReadString(theme, L"Selection");
        DWORD accent = 0; BOOL opaque;
        DwmGetColorizationColor(&accent, &opaque);
        g_colors = ColorsOf(back.empty() ? nullptr : back.c_str(), chosen.empty() ? nullptr : chosen.c_str(), accent);
        const auto dir = LocalData();
        g_animate = true; g_sixty = false;
        try
        {
            const auto config = KosStart::ParseConfig(ReadUtf8(dir + L"\\Start\\start.json"));
            g_animate = KosStart::AnimationsOn(config, ReadUtf8(dir + L"\\Toolbox\\settings.json"));
            g_sixty = config.Sixty;
        }
        catch (...) {} // a broken file: the defaults
    }

    /// Once at the start, never shown: Windows loads Direct2D and the fonts now, not at the first Win+V (about 0.4 s).
    void Warm()
    {
        ReadLook();
        g_size = { static_cast<LONG>(Wide + 2 * Margin), static_cast<LONG>(High + 2 * Margin) };
        Paint();
        DropDrawing();
        HeapCompact(GetProcessHeap(), 0);
    }

    /// The keyboard comes to this window. Windows sometimes refuses it (seen with the Windows key still down, and when a menu behind ends):
    /// then a key that means nothing is sent from here, which mostly changes its mind; else it is asked again until it works.
    double g_focusAt;
    bool HasKeyboard() { return SetForegroundWindow(g_window) && GetForegroundWindow() == g_window; }
    void TakeKeyboard()
    {
        if (HasKeyboard()) return;
        INPUT none[2]{};
        for (auto& i : none) { i.type = INPUT_KEYBOARD; i.ki.wVk = 0xE8; }
        none[1].ki.dwFlags = KEYEVENTF_KEYUP;
        SendInput(2, none, sizeof(INPUT));
        if (HasKeyboard()) { Perf(L"keyboard: after a key of its own"); return; }
        g_focusAt = Now();
        SetTimer(g_window, FocusTimer, 15, nullptr);
    }
    void FocusStep()
    {
        if (GetAsyncKeyState(VK_LWIN) < 0 || GetAsyncKeyState(VK_RWIN) < 0) g_focusAt = Now();
        const HWND front = GetForegroundWindow();
        if (front == g_window || ((!front || front == g_target) && HasKeyboard())) { KillTimer(g_window, FocusTimer); Perf(L"keyboard: on a later try"); }
        else if ((front && front != g_target) || Now() - g_focusAt > 500) Hide(); // never a window that looks ready while the keys go elsewhere
    }

    void Open()
    {
        const double from = Now();
        GetCursorPos(&g_mouse);
        g_target = GetForegroundWindow();
        ReadLook();
        const RECT anchor = Anchor(g_target);
        const HMONITOR monitor = MonitorFromRect(&anchor, MONITOR_DEFAULTTONEAREST);
        MONITORINFO on{ sizeof on }; GetMonitorInfoW(monitor, &on);
        UINT dpi = 96, dpiY; GetDpiForMonitor(monitor, MDT_EFFECTIVE_DPI, &dpi, &dpiY);
        g_scale = dpi / 96.0f;
        const auto px = [](float v) { return static_cast<LONG>(std::lround(v * g_scale)); };
        const POINT at = Place(anchor, { px(Wide), px(High) }, on.rcWork, px(6));
        g_at = { at.x - px(Margin), at.y - px(Margin) };
        g_size = { px(Wide + 2 * Margin), px(High + 2 * Margin) };
        g_filter = Filter::All;
        g_scroll = {}; g_mark = {}; g_caret = true;
        Refresh(false, false);
        g_openedAt = Now(); g_opening = g_animate;
        SetWindowPos(g_window, HWND_TOPMOST, g_at.x, g_at.y, g_size.cx, g_size.cy, SWP_NOACTIVATE);
        Paint();
        g_dirty = false;
        ShowWindow(g_window, SW_SHOWNOACTIVATE);
        Perf(L"open %.1f ms (%zu rows)", Now() - from, g_view.size());
        // A menu of the program behind stays open: the keyboard comes here only once it ends by itself.
        GUITHREADINFO g{ sizeof g };
        DWORD pid = 0;
        const DWORD thread = GetWindowThreadProcessId(g_target, &pid);
        if (g_target && GetGUIThreadInfo(thread, &g) && (g.flags & (GUI_INMENUMODE | GUI_POPUPMENUMODE | GUI_SYSTEMMENUMODE)))
            g_menuHook = SetWinEventHook(EVENT_SYSTEM_MENUEND, EVENT_SYSTEM_MENUEND, nullptr, MenuEnded, pid, thread, WINEVENT_OUTOFCONTEXT);
        else TakeKeyboard();
        const UINT blink = GetCaretBlinkTime();
        if (blink != INFINITE) SetTimer(g_window, CaretTimer, blink, nullptr);
    }

    // ---------- pasting ----------
    int Integrity(DWORD pid)
    {
        int level = -1;
        const HANDLE p = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid); HANDLE token = nullptr;
        if (p && OpenProcessToken(p, TOKEN_QUERY, &token))
        {
            BYTE buffer[64]; DWORD n = 0;
            if (GetTokenInformation(token, TokenIntegrityLevel, buffer, sizeof buffer, &n))
            {
                const auto sid = reinterpret_cast<TOKEN_MANDATORY_LABEL*>(buffer)->Label.Sid;
                level = static_cast<int>(*GetSidSubAuthority(sid, *GetSidSubAuthorityCount(sid) - 1u));
            }
            CloseHandle(token);
        }
        if (p) CloseHandle(p);
        return level;
    }
    /// The program behind runs above this one: Windows drops the keys sent to it.
    bool Refuses(HWND target)
    {
        DWORD pid = 0;
        if (!target || !GetWindowThreadProcessId(target, &pid)) return false;
        const int level = Integrity(pid);
        return level < 0 || level > Integrity(GetCurrentProcessId());
    }

    HGLOBAL Global(const void* data, size_t size)
    {
        const HGLOBAL h = GlobalAlloc(GMEM_MOVEABLE, size);
        if (void* p = h ? GlobalLock(h) : nullptr) { memcpy(p, data, size); GlobalUnlock(h); return h; }
        if (h) GlobalFree(h);
        return nullptr;
    }
    bool Set(UINT format, HGLOBAL h)
    {
        if (!h) return false;
        if (SetClipboardData(format, h)) return true;
        GlobalFree(h);
        return false;
    }
    /// The picture as a DIB for programs that don't take PNG: what is transparent becomes white, as in Paint.
    HGLOBAL Dib(const Item& i)
    {
        static const uint8_t signature[] = { 0x89, 'P', 'N', 'G' };
        if (i.Raw && memcmp(i.Raw->data(), signature, 4) != 0) return Global(i.Raw->data() + sizeof(BITMAPFILEHEADER), i.Raw->size() - sizeof(BITMAPFILEHEADER));
        com_ptr<IWICImagingFactory> wic; Bytes px; int w = 0, h = 0;
        CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(wic.put()));
        if (!wic || !Pixels(Decode(wic.get(), i.Raw ? *i.Raw : i.Png, GUID_WICPixelFormat32bppPBGRA).get(), px, w, h)) return nullptr;
        const HGLOBAL to = GlobalAlloc(GMEM_MOVEABLE, sizeof(BITMAPINFOHEADER) + px.size());
        auto p = static_cast<uint8_t*>(to ? GlobalLock(to) : nullptr);
        if (!p) { if (to) GlobalFree(to); return nullptr; }
        const BITMAPINFOHEADER head{ sizeof head, w, h, 1, 32, BI_RGB, static_cast<DWORD>(px.size()) };
        memcpy(p, &head, sizeof head);
        p += sizeof head;
        const size_t line = static_cast<size_t>(w) * 4;
        for (int y = 0; y < h; y++)
        {
            const uint8_t* s = px.data() + line * (h - 1 - y);
            for (size_t x = 0; x < line; x += 4, p += 4, s += 4) { const int white = 255 - s[3]; for (int c = 0; c < 3; c++) p[c] = static_cast<uint8_t>(s[c] + white); p[3] = 255; }
        }
        GlobalUnlock(to);
        return to;
    }

    bool Copy(const Item& i, bool plain)
    {
        const HGLOBAL dib = i.What == Kind::Image ? Dib(i) : nullptr; // before the clipboard is opened: it takes a moment
        bool open = false;
        for (int t = 0; t < 10 && !(open = OpenClipboard(g_window)); t++) Sleep(10);
        if (!open) { if (dib) GlobalFree(dib); return false; }
        EmptyClipboard();
        bool ok = false;
        if (i.What == Kind::Image)
        {
            if (!i.Png.empty()) Set(FormatPng, Global(i.Png.data(), i.Png.size()));
            ok = Set(CF_DIB, dib);
        }
        else if (i.What == Kind::Files && !plain)
        {
            std::wstring names = i.Text + L'\n' + L'\n';
            std::replace(names.begin(), names.end(), L'\n', L'\0');
            Bytes data(sizeof(DROPFILES) + names.size() * 2);
            const DROPFILES head{ sizeof(DROPFILES), {}, FALSE, TRUE };
            memcpy(data.data(), &head, sizeof head);
            memcpy(data.data() + sizeof head, names.data(), names.size() * 2);
            const DWORD copy = DROPEFFECT_COPY; // a cut done once isn't done again
            Set(FormatEffect, Global(&copy, sizeof copy));
            ok = Set(CF_HDROP, Global(data.data(), data.size()));
        }
        else
        {
            std::wstring text = i.Text;
            if (i.What == Kind::Files) for (size_t at = 0; (at = text.find(L'\n', at)) != std::wstring::npos; at += 2) text.replace(at, 1, L"\r\n");
            ok = Set(CF_UNICODETEXT, Global(text.c_str(), (text.size() + 1) * 2));
            if (!plain && !i.Html.empty()) Set(FormatHtml, Global(i.Html.c_str(), i.Html.size() + 1));
            if (!plain && !i.Rtf.empty()) Set(FormatRtf, Global(i.Rtf.c_str(), i.Rtf.size() + 1));
        }
        CloseClipboard();
        return ok;
    }

    double g_pasteAt; DWORD g_pasteCopy;
    void SendPaste()
    {
        std::vector<INPUT> in;
        const auto key = [&](WORD vk, bool up) { INPUT i{}; i.type = INPUT_KEYBOARD; i.ki.wVk = vk; i.ki.wScan = static_cast<WORD>(MapVirtualKeyW(vk, MAPVK_VK_TO_VSC)); i.ki.dwFlags = (up ? KEYEVENTF_KEYUP : 0) | (vk == VK_LWIN || vk == VK_RWIN || vk == VK_RMENU || vk == VK_RCONTROL ? KEYEVENTF_EXTENDEDKEY : 0); in.push_back(i); };
        const auto held = [](int vk) { return GetAsyncKeyState(vk) < 0; };
        if (held(VK_LWIN) || held(VK_RWIN)) { key(0xE8, false); key(0xE8, true); } // an unassigned key: letting Win go then opens no Start menu
        for (const int vk : { VK_LWIN, VK_RWIN, VK_LSHIFT, VK_RSHIFT, VK_LMENU, VK_RMENU, VK_LCONTROL, VK_RCONTROL }) if (held(vk)) key(static_cast<WORD>(vk), true);
        key(VK_LCONTROL, false); key('V', false); key('V', true); key(VK_LCONTROL, true);
        SendInput(static_cast<UINT>(in.size()), in.data(), sizeof(INPUT));
    }
    void Choose(int index, bool plain)
    {
        if (index < 0 || index >= static_cast<int>(g_view.size())) return;
        const auto item = g_view[index];
        bool copied = false;
        try { copied = Copy(*item, plain); } catch (const std::bad_alloc&) {}
        const DWORD copy = GetClipboardSequenceNumber();
        if (!copied) { g_message = Text::Busy(); Redraw(); return; }
        if (Refuses(g_target)) { g_message = Text::AdminTarget(); Redraw(); return; }
        const HWND target = g_target;
        if (target && IsWindow(target)) SetForegroundWindow(target); // while this window is in front: only then may it choose the next one
        Hide();
        g_pasteAt = Now();
        g_pasteCopy = copy;
        if (target) SetTimer(g_window, PasteTimer, 10, nullptr);
    }
    /// The keys go only once the program behind really has the keyboard; never to another one that came in front instead.
    void PasteStep()
    {
        const double waited = Now() - g_pasteAt;
        GUITHREADINFO g{ sizeof g };
        const bool there = GetForegroundWindow() == g_target && GetGUIThreadInfo(0, &g) && (g.hwndFocus || waited > 150); // 0: the one in front. A console's own thread isn't the one Windows names for it
        if (!there && waited < 1000) return;
        KillTimer(g_window, PasteTimer);
        if (there && (GetClipboardSequenceNumber() != g_pasteCopy || GetClipboardOwner() != g_window)) { Perf(L"paste not sent: something else was copied"); return; } // never another program's text
        if (there) { SendPaste(); Perf(L"paste sent after %.0f ms", waited); }
    }

    // ---------- what the keys and the mouse do ----------
    void Saved(bool ok) { if (!ok) g_message = Text::NotSaved(); }
    void TogglePin(int index)
    {
        if (index < 0 || index >= static_cast<int>(g_view.size())) return;
        const auto item = g_view[index];
        if (!g_history.Pin(item->Id, !item->Pinned)) g_message = Text::PinFull();
        else Saved(SavePinned());
        Refresh(true);
    }
    void Delete(int index)
    {
        if (index < 0 || index >= static_cast<int>(g_view.size())) return;
        const auto item = g_view[index];
        g_history.Remove(item->Id);
        if (item->Pinned) Saved(SavePinned());
        ClosePreview();
        Refresh(true);
    }
    void SetFilter(int f) { g_filter = static_cast<Filter>((f + 5) % 5); ClosePreview(); Refresh(false); }

    void ShowMenu(const D2D1_RECT_F& under)
    {
        // Dark, as KOS Engine's tray menu (uxtheme's calls have no names; without them the menu is light).
        static const bool dark = []
        {
            const auto ux = LoadLibraryExW(L"uxtheme.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
            const auto mode = ux ? reinterpret_cast<int(WINAPI*)(int)>(GetProcAddress(ux, MAKEINTRESOURCEA(135))) : nullptr;
            const auto flush = ux ? reinterpret_cast<void(WINAPI*)()>(GetProcAddress(ux, MAKEINTRESOURCEA(136))) : nullptr;
            if (mode && flush) { mode(2); flush(); }
            return true;
        }();
        (void)dark;
        enum { Five = 1, Until, Resume, Ignore, First = 100 };
        std::vector<std::wstring> list; { std::lock_guard g(g_settingsLock); list = g_ignored; }
        const auto item = g_view.empty() ? nullptr : g_view[g_selected];
        const HMENU menu = CreatePopupMenu(), programs = CreatePopupMenu();
        if (Paused()) AppendMenuW(menu, MF_STRING, Resume, Text::Resume());
        else { AppendMenuW(menu, MF_STRING, Five, Text::PauseFive()); AppendMenuW(menu, MF_STRING, Until, Text::PauseOpen()); }
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        if (item && !item->Exe.empty() && !Listed(list, item->Exe)) AppendMenuW(menu, MF_STRING, Ignore, Say(Text::IgnoreThis(), item->App.c_str()).c_str());
        for (size_t i = 0; i < list.size(); i++) AppendMenuW(programs, MF_STRING | MF_CHECKED, First + i, list[i].c_str());
        AppendMenuW(menu, MF_POPUP | (list.empty() ? MF_GRAYED : 0), reinterpret_cast<UINT_PTR>(programs), Text::Ignored());
        const POINT at{ g_at.x + static_cast<LONG>((Margin + under.right) * g_scale), g_at.y + static_cast<LONG>((Margin + under.top) * g_scale) };
        const UINT chosen = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTALIGN | TPM_BOTTOMALIGN, at.x, at.y, g_window, nullptr);
        DestroyMenu(menu);
        if (chosen == Five) g_pausedUntil = GetTickCount64() + 5 * 60 * 1000;
        else if (chosen == Until) g_pausedUntil = ~0ull;
        else if (chosen == Resume) g_pausedUntil = 0;
        else if (chosen == Ignore) { list.push_back(item->Exe); WriteIgnored(list); }
        else if (chosen >= First && chosen - First < list.size()) { list.erase(list.begin() + (chosen - First)); WriteIgnored(list); }
        Redraw();
    }
    Hit HitAt(LPARAM l)
    {
        const float x = GET_X_LPARAM(l) / g_scale - Margin, y = GET_Y_LPARAM(l) / g_scale - Margin;
        for (auto h = g_hits.rbegin(); h != g_hits.rend(); ++h) if (x >= h->Box.left && x < h->Box.right && y >= h->Box.top && y < h->Box.bottom) return *h;
        return { {}, Act::None, 0 };
    }

    void Key(WPARAM key)
    {
        const bool ctrl = GetKeyState(VK_CONTROL) < 0, shift = GetKeyState(VK_SHIFT) < 0, alt = GetKeyState(VK_MENU) < 0;
        if (key != VK_SHIFT && key != VK_CONTROL && key != VK_MENU && !g_message.empty()) { g_message.clear(); Redraw(); }
        if (ctrl && !alt && ((key >= '1' && key <= '9') || (key >= VK_NUMPAD1 && key <= VK_NUMPAD9))) { Choose(static_cast<int>(key - (key <= '9' ? '1' : VK_NUMPAD1)), shift); return; }
        const int step = key == VK_DOWN ? 1 : key == VK_UP ? -1 : key == VK_NEXT ? 6 : key == VK_PRIOR ? -6 : 0;
        if (step && g_preview) { g_previewScroll += step * 40; Redraw(); return; }
        if (step) { Select(g_selected + step); return; }
        switch (key)
        {
        case VK_HOME: Select(0); break;
        case VK_END: Select(static_cast<int>(g_view.size()) - 1); break;
        case VK_RETURN: Choose(g_selected, shift); break;
        case VK_DELETE: Delete(g_selected); break;
        case VK_TAB: SetFilter(static_cast<int>(g_filter) + (shift ? -1 : 1)); break;
        case 'P': if (ctrl && !alt) TogglePin(g_selected); break;
        case VK_ESCAPE:
            if (g_preview) { ClosePreview(); break; }
            { const HWND back = g_target; if (back && IsWindow(back)) SetForegroundWindow(back); Hide(); }
            break;
        }
    }
    void Char(wchar_t c)
    {
        if (c == L' ' && g_query.empty()) { if (g_preview) ClosePreview(); else OpenPreview(); Redraw(); return; }
        if (c == 8 || c == 127) // Backspace; Ctrl+Backspace: all of it
        {
            if (g_query.empty()) return;
            if (c == 127) g_query.clear();
            else { const bool pair = IS_LOW_SURROGATE(g_query.back()) && g_query.size() > 1; g_query.resize(g_query.size() - (pair ? 2 : 1)); }
        }
        else if (c >= 32 && g_query.size() < 200) g_query += c;
        else return;
        g_caret = true;
        ClosePreview();
        Refresh(false);
    }

    LRESULT Handle(HWND h, UINT m, WPARAM w, LPARAM l)
    {
        switch (m)
        {
        case WM_HOTKEY:
            KillTimer(h, PasteTimer);
            if (Visible()) { const HWND back = g_target; if (GetForegroundWindow() == h && back && IsWindow(back)) SetForegroundWindow(back); Hide(); }
            else Open();
            return 0;
        case WmTaken:
        {
            std::vector<ItemPtr> taken;
            { std::lock_guard g(g_takenLock); taken.swap(g_taken); }
            for (const auto& i : taken)
                if (const auto kept = g_history.Add(i); kept == i && i->Raw) QueuePicture(i);
                else if (kept && kept->Pinned) SavePinned(); // its time changed
            if (Visible()) { g_drawn.clear(); Refresh(true); }
            return 0;
        }
        case WmPicture:
        {
            std::vector<Picture> made;
            { std::lock_guard g(g_picturesLock); made.swap(g_made); }
            for (auto& p : made)
            {
                if (p.Png.empty()) { g_history.Remove(p.Id); continue; } // not a picture Windows can read
                const auto item = g_history.Find(p.Id);
                if (g_history.SetImage(p.Id, std::move(p.Png), std::move(p.Thumb), p.W, p.H, p.ThumbW, p.ThumbH) && item->Pinned) SavePinned();
            }
            if (Visible()) { g_drawn.clear(); Refresh(true); }
            return 0;
        }
        case WmPreview:
            { std::lock_guard g(g_previewLock); if (g_preview && g_previewId == g_preview->Id && !g_previewMade.empty()) { g_previewPixels = std::move(g_previewMade); g_previewMade = {}; g_previewW = g_madeW; g_previewH = g_madeH; } }
            Redraw();
            return 0;
        case WmRetryKey: if (!g_hotkey) TakeHotkey(); return 0;
        case WmMenuEnded:
            if (g_menuHook) { UnhookWinEvent(g_menuHook); g_menuHook = nullptr; }
            if (Visible()) TakeKeyboard();
            return 0;
        case WM_TIMER:
            if (w == PasteTimer) PasteStep();
            else if (w == FocusTimer) FocusStep();
            else if (w == CaretTimer) { g_caret = !g_caret; Redraw(); }
            return 0;
        case WM_ACTIVATE: if (LOWORD(w) == WA_INACTIVE && Visible()) Hide(); return 0;
        case WM_KEYDOWN: Key(w); return 0;
        case WM_CHAR: Char(static_cast<wchar_t>(w)); return 0;
        case WM_MOUSEMOVE:
        {
            POINT mouse; GetCursorPos(&mouse);
            if (mouse.x == g_mouse.x && mouse.y == g_mouse.y) return 0; // Windows sends one when the window opens under a mouse that didn't move: it chooses nothing
            g_mouse = mouse;
            const auto hit = HitAt(l);
            TRACKMOUSEEVENT t{ sizeof t, TME_LEAVE, h, 0 }; TrackMouseEvent(&t);
            if (hit.What == g_hover.What && hit.Index == g_hover.Index) return 0;
            g_hover = hit;
            if (!g_preview && (hit.What == Act::Row || hit.What == Act::Pin || hit.What == Act::Delete) && hit.Index != g_selected) Select(hit.Index);
            Redraw();
            return 0;
        }
        case WM_MOUSELEAVE: g_hover = { {}, Act::None, 0 }; Redraw(); return 0;
        case WM_MOUSEACTIVATE: return MA_ACTIVATE;
        case WM_LBUTTONUP:
        {
            const auto hit = HitAt(l);
            if (!g_message.empty()) { g_message.clear(); Redraw(); }
            switch (hit.What)
            {
            case Act::Row: Choose(hit.Index, GetKeyState(VK_SHIFT) < 0); break;
            case Act::Pin: TogglePin(hit.Index); break;
            case Act::Delete: Delete(hit.Index); break;
            case Act::Tab: SetFilter(hit.Index); break;
            case Act::Clear: g_history.Clear(); ClosePreview(); Refresh(false); break;
            case Act::Menu: ShowMenu(hit.Box); break;
            default: break;
            }
            return 0;
        }
        case WM_MOUSEWHEEL:
        {
            const float by = -GET_WHEEL_DELTA_WPARAM(w) / 120.0f * 108;
            if (g_preview) g_previewScroll += by;
            else GlideTo(g_scroll, std::clamp(g_scroll.To + by, 0.0f, std::max(0.0f, g_length - ListH())), Now(), g_animate ? 120.0f : 0.0f);
            Redraw();
            return 0;
        }
        case WM_DISPLAYCHANGE: if (Visible()) Hide(); return 0;
        case WM_CLOSE: DestroyWindow(h); return 0;
        case WM_DESTROY: PostQuitMessage(0); return 0;
        }
        return DefWindowProcW(h, m, w, l);
    }
}

namespace
{
    /// Out of memory, or of threads: this message is skipped, the list stays.
    LRESULT CALLBACK WindowProc(HWND h, UINT m, WPARAM w, LPARAM l)
    {
        try { return Handle(h, m, w, l); } catch (const std::exception&) { return 0; }
    }
    /// What was copied must not reach an error report or a dump: a crash just ends the process (the engine starts it again).
    /// shortcut: a fail-fast (heap corruption, a stack cookie) goes to Windows all the same: a report then leaves the heap out, a full dump
    /// someone turned on (LocalDumps) doesn't. Nothing in the process can refuse that one.
    void KeepOutOfReports()
    {
        SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX);
        SetUnhandledExceptionFilter([](EXCEPTION_POINTERS*) -> LONG { TerminateProcess(GetCurrentProcess(), 1); return EXCEPTION_EXECUTE_HANDLER; });
        _set_abort_behavior(0, _WRITE_ABORT_MSG | _CALL_REPORTFAULT);
        WerSetFlags(WER_FAULT_REPORTING_FLAG_NOHEAP);
    }
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, PWSTR commandLine, int)
{
    g_instance = instance;
    const auto single = CreateMutexW(nullptr, TRUE, L"Local\\KosClip");
    if (!single || GetLastError() == ERROR_ALREADY_EXISTS) return 0;
    KeepOutOfReports();
    g_perf = commandLine && wcsstr(commandLine, L"--perf");
    QueryPerformanceFrequency(&g_freq);
    if (FAILED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED))) return 1;
    WNDCLASSW c{ 0, WindowProc, 0, 0, instance, nullptr, LoadCursorW(nullptr, IDC_ARROW), nullptr, nullptr, WindowClass };
    RegisterClassW(&c);
    g_window = CreateWindowExW(WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_LAYERED, WindowClass, Text::Title(), WS_POPUP, 0, 0, 0, 0, nullptr, nullptr, instance, nullptr);
    if (!g_window) return 1;
    ReadIgnored();
    LoadPinned();
    HKEY settings = nullptr;
    const HANDLE changed = CreateEventW(nullptr, FALSE, FALSE, nullptr), ready = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    if (!changed || !ready || RegCreateKeyExW(HKEY_CURRENT_USER, SettingsKey, 0, nullptr, 0, KEY_NOTIFY | KEY_READ, nullptr, &settings, nullptr) != ERROR_SUCCESS) return 1;
    const auto watch = [&] { RegNotifyChangeKeyValue(settings, FALSE, REG_NOTIFY_CHANGE_LAST_SET, changed, TRUE); };
    watch();
    TakeHotkey();
    std::thread(Listen, ready).detach();
    WaitForSingleObject(ready, INFINITE);
    if (!g_listener) return 1;
    Warm();

    double last = 0, spent = 0, worst = 0, began = 0; int frames = 0;
    for (;;)
    {
        MSG m;
        while (PeekMessageW(&m, nullptr, 0, 0, PM_REMOVE))
        {
            if (m.message == WM_QUIT) return static_cast<int>(m.wParam);
            TranslateMessage(&m);
            DispatchMessageW(&m);
        }
        const double now = Now();
        const bool moving = Visible() && Moving(now);
        if (Visible() && (g_dirty || moving || frames))
        {
            // At the monitor's rate while something moves, after every key and click already waiting; the last frame is drawn at rest.
            if (!moving || KosStart::FrameDue(now - last, g_sixty))
            {
                last = now;
                g_dirty = false;
                g_rows.Settle(now);
                Paint();
                const double took = Now() - now;
                if (moving && !frames) began = now;
                if (moving) { frames++; spent += took; worst = std::max(worst, took); }
                else if (frames) { Perf(L"motion: %d frames in %.0f ms, %.2f ms each, worst %.2f", frames, now - began, spent / frames, worst); frames = 0; spent = worst = 0; }
            }
            if (moving) { if (FAILED(DwmFlush())) Sleep(4); continue; }
            continue;
        }
        if (!Visible()) { frames = 0; spent = worst = 0; }
        if (MsgWaitForMultipleObjectsEx(1, &changed, INFINITE, QS_ALLINPUT, MWMO_INPUTAVAILABLE) == WAIT_OBJECT_0)
        {
            watch();
            TakeHotkey();
            ReadIgnored();
        }
    }
}
