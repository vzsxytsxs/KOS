#pragma once
// What KOS Tasks reads from Windows, once a second, on a thread of its own. It opens no process: the list, the times, the memory and
// the paths come from the system's own tables (NtQuerySystemInformation), the graphics card, the disks and the processor's speed from
// Windows' performance counters (PDH), the services from the service manager. So a game an anti-cheat protects is read like any other
// program, without a handle to it.
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <map>
#include <memory>
#include <string>
#include <vector>
#include "TasksCore.h"

namespace KosTasks
{
    struct GpuCard { uint32_t Luid = 0; std::wstring Name; uint64_t Memory = 0; double Use = 0; uint64_t Used = 0; double Celsius = 0; /* 0: not given */ };
    struct Disk { int Number = 0; std::wstring Letters, Model; double Active = 0, Read = 0, Write = 0, Response = 0; /* percent, bytes/s, bytes/s, ms */ };
    struct Network { uint64_t Luid = 0; std::wstring Name, Adapter; double Send = 0, Receive = 0, Link = 0; /* bits/s */ };

    struct Sample
    {
        std::vector<Process> Processes;
        long Error = 0;       // the process list couldn't be read: Windows' status
        bool Early = false;    // asked for between two regular readings: the charts, one point a second, leave it out
        bool Measured = false; // the second reading on: CPU, disk and network have numbers
        double Cpu = 0, Mhz = 0;
        std::wstring CpuName;
        uint32_t Threads = 0;
        uint64_t MemoryTotal = 0, MemoryAvailable = 0, Committed = 0, CommitLimit = 0, Cached = 0;
        std::vector<GpuCard> Cards;
        std::vector<Disk> Disks;
        std::vector<Network> Networks;
        /// The busiest card's use.
        double Gpu() const { double most = 0; for (const GpuCard& c : Cards) most = (std::max)(most, c.Use); return most; }
    };

    /// Whether a process runs from the same file as this one (asked by its number: it isn't opened).
    bool SameProgram(uint32_t pid);

    class Sampler
    {
    public:
        Sampler();
        ~Sampler();
        /// The process list alone (no counters), for the window's first frame.
        std::unique_ptr<Sample> First();
        /// Starts the thread: every second it posts message to window, which then calls Take. The message carries nothing: any program can
        /// post one, so a pointer in it could never be trusted.
        void Start(HWND window, UINT message);
        /// The newest reading; null when it was taken already.
        std::unique_ptr<Sample> Take();
        /// Something on screen changed: read now, not at the next second (at most four times a second).
        void Soon();
        /// Minimized: the thread waits, and nothing is read until it is false again.
        void Pause(bool paused);
    private:
        struct State;
        std::unique_ptr<State> _state;
    };
}
