#pragma once
// The channel to KOS Engine for the phone's panel. The engine hands the name of a named pipe (WM_COPYDATA to KosStart.Claim); only a pipe
// whose other end is the KosEngine.exe beside this program is read. What it says is kept in memory only, never logged, and forgotten when
// the phone or the engine leaves. No phone panel in the toolbox: no message, no thread, nothing. Part of KosStart.cpp.
#include "PhoneCore.h"

namespace
{
    const ULONG_PTR PhonePipeTag = 0x4B4F5350; // "KOSP" (PhonePanelHost.PipeTag)
    /// A file on its way to the phone, or a picture on its way here (PhoneFiles.h).
    struct PhoneMove { bool On = false, Go = false, Ended = false, Ok = false; std::wstring Name; long long Size = 0, Moved = 0; bool Stop = false; int N = 0; ULONGLONG At = 0; };
    int g_moveCount = 0; // under g_phoneLock: each transfer's number, so that a late line never touches the next one
    struct PhoneShared
    {
        PhoneMove Out, In;
        std::map<std::wstring, std::wstring> Photos; // by id: a small JPEG, base64
        PhoneView View; std::map<std::wstring, std::wstring> Icons; // by id: a PNG, base64
        std::vector<std::pair<std::wstring, bool>> Done; // what requests came to, not shown yet
        unsigned Seq = 0; // counts the lines taken
    };
    std::mutex g_phoneLock;
    PhoneShared& g_phoneShared = *new PhoneShared; // never destroyed, as g_shared
    HANDLE g_phonePipe = INVALID_HANDLE_VALUE; // under g_phoneLock
    std::atomic<bool> g_phoneReading;
    Worker& g_phoneWorker = *new Worker{ .Failed = JobFailed };

    /// An overlapped read or write waited for; false when the pipe broke (or a write took over 30 s: the engine waits on the phone's network for a file's parts).
    bool PhoneIo(HANDLE pipe, void* data, DWORD size, DWORD& done, bool write)
    {
        OVERLAPPED o{};
        o.hEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        if (!o.hEvent) return false;
        bool ok = write ? WriteFile(pipe, data, size, nullptr, &o) : ReadFile(pipe, data, size, nullptr, &o);
        if (!ok && GetLastError() == ERROR_IO_PENDING)
        {
            if (write && WaitForSingleObject(o.hEvent, 30000) != WAIT_OBJECT_0) CancelIoEx(pipe, &o);
            ok = true;
        }
        if (ok) ok = GetOverlappedResult(pipe, &o, &done, TRUE) != FALSE;
        CloseHandle(o.hEvent);
        return ok;
    }

    bool EngineAt(HANDLE pipe)
    {
        ULONG pid = 0;
        wchar_t own[MAX_PATH * 2];
        const DWORD n = GetModuleFileNameW(nullptr, own, static_cast<DWORD>(std::size(own)));
        if (!n || n == std::size(own) || !GetNamedPipeServerProcessId(pipe, &pid)) return false;
        const std::wstring exe(own);
        return SameText(ImageOf(pid), exe.substr(0, exe.find_last_of(L'\\') + 1) + L"KosEngine.exe");
    }

    /// The engine's pipe of that name; INVALID_HANDLE_VALUE when it isn't there, or its other end isn't the engine beside this program.
    HANDLE OpenEnginePipe(const std::wstring& name)
    {
        // SECURITY_IDENTIFICATION: whoever made the pipe can't act as this user.
        const HANDLE pipe = CreateFileW((L"\\\\.\\pipe\\" + name).c_str(), GENERIC_READ | GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, FILE_FLAG_OVERLAPPED | SECURITY_SQOS_PRESENT | SECURITY_IDENTIFICATION, nullptr);
        if (pipe == INVALID_HANDLE_VALUE || EngineAt(pipe)) return pipe;
        CloseHandle(pipe);
        Log(L"a channel offered isn't KOS Engine's: refused");
        return INVALID_HANDLE_VALUE;
    }

    /// Hands each line to take, until the pipe ends or one is too long.
    void PipeLines(HANDLE pipe, const std::function<void(const std::wstring&)>& take)
    {
        std::string bytes;
        char part[16 * 1024];
        DWORD n = 0;
        while (PhoneIo(pipe, part, sizeof part, n, false) && n > 0 && bytes.size() + n <= MaxPhoneLine)
        {
            bytes.append(part, n);
            size_t from = 0;
            for (size_t end; (end = bytes.find('\n', from)) != std::string::npos; from = end + 1)
            {
                const int size = static_cast<int>(end - from), wide = MultiByteToWideChar(CP_UTF8, 0, bytes.data() + from, size, nullptr, 0);
                std::wstring text(wide, L'\0');
                MultiByteToWideChar(CP_UTF8, 0, bytes.data() + from, size, text.data(), wide);
                take(text);
            }
            if (from) { bytes.erase(0, from); PanelChanged(); }
        }
    }

    /// A line to the engine, through a handle of its own: the reader may close the other one meanwhile. False: it isn't there, or didn't take it.
    bool PipeSend(std::mutex& lock, const HANDLE& from, const std::wstring& line)
    {
        HANDLE pipe = INVALID_HANDLE_VALUE;
        {
            std::lock_guard g(lock);
            if (from == INVALID_HANDLE_VALUE || !DuplicateHandle(GetCurrentProcess(), from, GetCurrentProcess(), &pipe, 0, FALSE, DUPLICATE_SAME_ACCESS)) return false;
        }
        const int n = WideCharToMultiByte(CP_UTF8, 0, line.c_str(), static_cast<int>(line.size()), nullptr, 0, nullptr, nullptr);
        std::string utf8(n, '\0');
        WideCharToMultiByte(CP_UTF8, 0, line.c_str(), static_cast<int>(line.size()), utf8.data(), n, nullptr, nullptr);
        utf8 += '\n';
        DWORD done = 0;
        const bool ok = PhoneIo(pipe, utf8.data(), static_cast<DWORD>(utf8.size()), done, true);
        CloseHandle(pipe);
        return ok;
    }

    void PhoneMovedLine(PhoneLine kind, const PhoneExtra& extra);
    void PhoneMovedOver();
    void PhoneText(const std::wstring& text);
    void PhoneTake(const std::wstring& json)
    {
        PhoneExtra x;
        std::unique_lock g(g_phoneLock);
        auto& s = g_phoneShared;
        const auto kind = ParsePhoneLine(json, s.View, x);
        switch (kind)
        {
        case PhoneLine::None: s.Icons.clear(); s.Photos.clear(); s.Done.clear(); PhoneMovedOver(); break;
        case PhoneLine::Icon: if (s.Icons.size() < 60) s.Icons[x.Id] = x.Data; break;
        case PhoneLine::Photo: s.Photos[x.Id] = x.Data; break;
        case PhoneLine::Phone: std::erase_if(s.Photos, [&](const auto& p) { return std::find(s.View.Photos.begin(), s.View.Photos.end(), p.first) == s.View.Photos.end(); }); break;
        case PhoneLine::Bad: return;
        case PhoneLine::Text: g.unlock(); PhoneText(x.Data); return; // the clipboard may wait on another program: not under the lock
        default: PhoneMovedLine(kind, x); break;
        }
        s.Seq++;
    }

    void PhoneRead(std::wstring name)
    {
        const HANDLE pipe = OpenEnginePipe(L"KOS-phone-" + name);
        if (pipe == INVALID_HANDLE_VALUE) return;
        { std::lock_guard g(g_phoneLock); g_phonePipe = pipe; }
        // However the reading ends, an exception too: the pipe closes and nothing of the phone stays.
        struct Forget
        {
            HANDLE Pipe;
            ~Forget()
            {
                {
                    std::lock_guard g(g_phoneLock);
                    g_phonePipe = INVALID_HANDLE_VALUE;
                    g_phoneShared.View = {}; g_phoneShared.Icons.clear(); g_phoneShared.Photos.clear(); g_phoneShared.Done.clear(); PhoneMovedOver();
                    g_phoneShared.Seq++;
                }
                CloseHandle(Pipe);
                PanelChanged();
            }
        } forget{ pipe };
        PipeLines(pipe, PhoneTake);
    }

    /// The hook thread's: a name the engine handed. One channel at a time; the engine offers again when this one ends.
    bool PhoneOffered(const COPYDATASTRUCT& data)
    {
        const auto text = static_cast<const wchar_t*>(data.lpData);
        if (data.cbData != 32 * sizeof(wchar_t) || !text || !PhonePipeId(text, 32) || g_phoneReading.exchange(true)) return false;
        std::thread([name = std::wstring(text, 32)]
        {
            try { winrt::init_apartment(winrt::apartment_type::multi_threaded); PhoneRead(name); }
            catch (...) { Log(L"phone panel: the channel failed"); }
            g_phoneReading = false;
        }).detach();
        return true;
    }

    /// One line to the engine, on the caller's thread (never the menu's): false when it isn't there.
    bool PhoneSend(const std::wstring& line)
    {
        return PipeSend(g_phoneLock, g_phonePipe, line);
    }
    void PhoneAsk(const std::wstring& what, bool on = false, const std::wstring& id = L"", const std::wstring& text = L"", int move = 0)
    {
        g_phoneWorker.Post([line = PhoneAskLine(what, on, id, text, move)] { PhoneSend(line); });
    }
}
