// The network of each process (Traffic.h).
#include "Traffic.h"
#include <evntrace.h>
#include <evntcons.h>
#include <mutex>
#include <utility>
#include <thread>
#include "TasksCore.h"

namespace KosTasks
{
    namespace
    {
        constexpr GUID KernelNetwork = { 0x7dd42a49, 0x5329, 0x4832, { 0x8d, 0xfd, 0x43, 0xd9, 0x79, 0x15, 0x3a, 0x88 } };
        constexpr ULONGLONG Ipv4AndIpv6 = 0x10 | 0x20; // the provider's two keywords
        // shortcut: one name for the PC, so a session a crash left behind is closed by the next start; two users with KOS Tasks open at once would need one each
        const wchar_t* const Name = L"KOS Tasks network";

        constexpr ULONG FlushTimerInMs = 0x10; // EVENT_TRACE_USE_MS_FLUSH_TIMER, which evntrace.h doesn't have

        struct Properties
        {
            EVENT_TRACE_PROPERTIES It{};
            wchar_t Room[64]{}; // where Windows writes the name
            Properties()
            {
                It.Wnode.BufferSize = sizeof *this;
                It.Wnode.Flags = WNODE_FLAG_TRACED_GUID;
                It.Wnode.ClientContext = 1;
                It.LogFileMode = EVENT_TRACE_REAL_TIME_MODE | FlushTimerInMs;
                It.LoggerNameOffset = offsetof(Properties, Room);
                It.BufferSize = 64; // KB
                It.FlushTimer = 200; // measured: the events come within half a second; by the second (the least without ms) they took up to three
            }
        };
    }

    struct Traffic::State
    {
        std::mutex Lock;
        std::map<uint32_t, uint64_t> Before, After; // under Lock: of the events until the last Take, and since
        int64_t Cut = 0, CutBefore = 0;             // when the last two were (FILETIMEs, as the events have); Cut under Lock
        TRACEHANDLE Session = 0, Reader = INVALID_PROCESSTRACE_HANDLE;
        std::thread Thread;
        bool On = false, Refused = false;

        static void WINAPI Event(EVENT_RECORD* e)
        {
            uint32_t pid = 0, bytes = 0;
            if (!ReadTraffic(e->EventHeader.EventDescriptor.Opcode, static_cast<const uint8_t*>(e->UserData), e->UserDataLength, pid, bytes)) return;
            auto& state = *static_cast<State*>(e->UserContext);
            const std::scoped_lock lock(state.Lock);
            if (state.After.size() > 10000 || state.Before.size() > 10000) return; // no PC has so many processes: made-up events
            (e->EventHeader.TimeStamp.QuadPart <= state.Cut ? state.Before : state.After)[pid] += bytes;
        }

        bool Open()
        {
            Properties left;
            ControlTraceW(0, Name, &left.It, EVENT_TRACE_CONTROL_STOP); // one a crash left behind
            Properties fresh;
            if (StartTraceW(&Session, Name, &fresh.It) != ERROR_SUCCESS) { Session = 0; return false; }
            EVENT_TRACE_LOGFILEW log{};
            log.LoggerName = const_cast<wchar_t*>(Name);
            log.ProcessTraceMode = PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD;
            log.EventRecordCallback = Event;
            log.Context = this;
            Reader = OpenTraceW(&log);
            if (Reader == INVALID_PROCESSTRACE_HANDLE) return false;
            Thread = std::thread([reader = Reader]() mutable { ProcessTrace(&reader, 1, nullptr, nullptr); });
            return true;
        }

        void Close()
        {
            if (Session) { Properties p; ControlTraceW(Session, nullptr, &p.It, EVENT_TRACE_CONTROL_STOP); } // the reader ends with it
            if (Reader != INVALID_PROCESSTRACE_HANDLE) CloseTrace(Reader);
            if (Thread.joinable()) Thread.join();
            Session = 0;
            Reader = INVALID_PROCESSTRACE_HANDLE;
        }
    };

    Traffic::Traffic() : _state(std::make_unique<State>()) {}
    Traffic::~Traffic() { _state->Close(); }

    bool Traffic::Listen(bool on)
    {
        State& s = *_state;
        if (s.On == on || s.Refused) return s.On;
        if (on && !s.Session && !s.Open()) { s.Close(); s.Refused = true; return false; } // not an administrator: asked once
        const ULONG error = EnableTraceEx2(s.Session, &KernelNetwork, on ? EVENT_CONTROL_CODE_ENABLE_PROVIDER : EVENT_CONTROL_CODE_DISABLE_PROVIDER, TRACE_LEVEL_INFORMATION, on ? Ipv4AndIpv6 : 0, 0, 0, nullptr);
        if (on && error != ERROR_SUCCESS) { s.Close(); s.Refused = true; return false; }
        if (on) { const std::scoped_lock lock(s.Lock); s.Before.clear(); s.After.clear(); s.Cut = s.CutBefore = 0; } // what was before says nothing of now
        s.On = on;
        return on;
    }

    std::unique_ptr<std::map<uint32_t, double>> Traffic::Take()
    {
        State& s = *_state;
        if (!s.On) return nullptr;
        FILETIME time;
        GetSystemTimePreciseAsFileTime(&time);
        const int64_t now = static_cast<int64_t>(time.dwHighDateTime) << 32 | time.dwLowDateTime;
        std::unique_ptr<std::map<uint32_t, double>> rates;
        {
            const std::scoped_lock lock(s.Lock);
            if (s.CutBefore && s.Cut > s.CutBefore)
            {
                rates = std::make_unique<std::map<uint32_t, double>>();
                for (const auto& [pid, bytes] : s.Before) (*rates)[pid] = static_cast<double>(bytes) * 1e7 / static_cast<double>(s.Cut - s.CutBefore);
            }
            s.Before = std::exchange(s.After, {});
            s.CutBefore = s.Cut;
            s.Cut = now;
        }
        return rates;
    }
}
