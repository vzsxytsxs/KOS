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
#include "Details.h"

namespace KosTasks
{
    struct GpuCard { uint32_t Luid = 0; std::wstring Name; uint64_t Memory = 0; double Use = 0; uint64_t Used = 0; double Celsius = 0; /* 0: not given */ };
    struct Disk { int Number = 0; std::wstring Letters, Model, Type; /* "SSD", "HDD" */ uint64_t Capacity = 0, Formatted = 0; bool System = false; double Active = 0, Read = 0, Write = 0, Response = 0; /* percent, bytes/s, bytes/s, ms */ };
    struct Network { uint64_t Luid = 0; std::wstring Name, Adapter, Type, V4, V6; double Send = 0, Receive = 0, Link = 0; /* bits/s */ };

    /// What doesn't change while the PC is on.
    struct Machine
    {
        double BaseMhz = 0;
        int Sockets = 0, Cores = 0, Logical = 0;
        uint64_t Cache[3]{}, Installed = 0; // the processor's three levels; the memory in the slots
        bool Virtualization = false;
        MemoryModules Modules;
        std::vector<CoreMark> Marks; // of each logical processor
    };

    struct Sample
    {
        std::vector<Process> Processes;
        std::vector<Process> Left; // closed since the last reading: only a name, a path and what it did on the network, which comes late
        long Error = 0;       // the process list couldn't be read: Windows' status
        bool Light = false;    // no process list in it: the window is minimized
        bool Counted = false;  // the graphics cards and disks have numbers: Windows' counters answered
        bool Early = false;    // asked for between two regular readings: the charts, one point a second, leave it out
        bool HasDisk = false, HasNetwork = false; // each process has its own: only as an administrator
        int64_t When = 0;      // the time of day, a FILETIME
        bool Measured = false; // the second reading on: CPU, disk and network have numbers
        double Cpu = 0, Mhz = 0;
        std::vector<double> CoreUse; // each logical processor's, percent; empty at the first reading
        std::wstring CpuName;
        uint32_t Count = 0, Threads = 0, Handles = 0; // Count: the processes
        Machine Pc;
        uint64_t MemoryTotal = 0, MemoryAvailable = 0, Committed = 0, CommitLimit = 0, Cached = 0, Paged = 0, Nonpaged = 0, Modified = 0, Free = 0;
        std::vector<GpuCard> Cards;
        std::vector<Disk> Disks;
        std::vector<Network> Networks;
        /// The busiest card's use.
        double Gpu() const { double most = 0; for (const GpuCard& c : Cards) most = (std::max)(most, c.Use); return most; }
    };

    /// Whether a process runs from the same file as this one (asked by its number: it isn't opened).
    bool SameProgram(uint32_t pid);

    /// A process's file, asked by its number: it isn't opened. Empty when Windows gives none.
    std::wstring PathOf(uint32_t pid);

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
        /// Minimized: only what the charts show is read, so they have no hole; no process list and no windows.
        void Light(bool light);
    private:
        struct State;
        std::unique_ptr<State> _state;
    };
}
