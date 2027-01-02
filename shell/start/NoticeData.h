#pragma once
// The channel to KOS Engine for its notices: the same kind as the phone's (PhoneData.h), another pipe, since the phone's exists only while
// the phone's panel is on. What it says is kept in memory only, never logged, and forgotten when the engine leaves. Part of KosStart.cpp.
#include "NoticeCore.h"

namespace
{
    const ULONG_PTR NoticePipeTag = 0x4B4F534E; // "KOSN" (NoticeHost.PipeTag)
    std::mutex g_noticeLock;
    NoticesView& g_noticesShared = *new NoticesView; // never destroyed, as g_shared
    HANDLE g_noticePipe = INVALID_HANDLE_VALUE; // under g_noticeLock
    std::atomic<bool> g_noticeReading;
    Worker& g_noticeWorker = *new Worker{ .Failed = JobFailed };

    void NoticesRead(const std::wstring& name)
    {
        const HANDLE pipe = OpenEnginePipe(L"KOS-notices-" + name);
        if (pipe == INVALID_HANDLE_VALUE) return;
        { std::lock_guard g(g_noticeLock); g_noticePipe = pipe; }
        struct Forget
        {
            HANDLE Pipe;
            ~Forget()
            {
                { std::lock_guard g(g_noticeLock); g_noticePipe = INVALID_HANDLE_VALUE; g_noticesShared = {}; }
                CloseHandle(Pipe);
                PanelChanged();
            }
        } forget{ pipe };
        PipeLines(pipe, [](const std::wstring& line) { std::lock_guard g(g_noticeLock); ParseNotices(line, g_noticesShared); });
    }

    // shortcut: asked when the channel is offered only; a taskbar changed to the Windows 10 style later keeps the list until KosStart.exe or
    // the engine starts again.
    bool XamlTaskbar();
    /// The hook thread's: a name the engine handed. Refused on a Windows 10-style taskbar, where nothing opens the list: the engine then
    /// takes nobody to be listing, and keeps no notice off the screen.
    bool NoticesOffered(const COPYDATASTRUCT& data)
    {
        const auto text = static_cast<const wchar_t*>(data.lpData);
        if (data.cbData != 32 * sizeof(wchar_t) || !text || !PhonePipeId(text, 32) || !XamlTaskbar() || g_noticeReading.exchange(true)) return false;
        std::thread([name = std::wstring(text, 32)]
        {
            try { winrt::init_apartment(winrt::apartment_type::multi_threaded); NoticesRead(name); }
            catch (...) { Log(L"notifications: the channel failed"); }
            g_noticeReading = false;
        }).detach();
        return true;
    }

    void NoticeAsk(const std::wstring& what, int id = 0, bool on = false)
    {
        g_noticeWorker.Post([line = NoticeAskLine(what, id, on)] { PipeSend(g_noticeLock, g_noticePipe, line); });
    }
}
