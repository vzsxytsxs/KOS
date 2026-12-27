#pragma once
// How much each process sends and receives: Windows' own events of its network (Microsoft-Windows-Kernel-Network), which only an administrator may listen to. They say
// who and how many bytes; where to is in them too and isn't read, and nothing is kept but the sums of the current second.
#include <windows.h>
#include <cstdint>
#include <map>
#include <memory>

namespace KosTasks
{
    class Traffic
    {
    public:
        Traffic();
        ~Traffic();
        /// Starts listening, or stops until the next time. False when Windows doesn't let it.
        bool Listen(bool on);
        /// The bytes a second of each process between the two calls before this one: Windows hands its events over a little late, and by now they have come. Null until
        /// there were two.
        std::unique_ptr<std::map<uint32_t, double>> Take();
    private:
        struct State;
        std::unique_ptr<State> _state;
    };
}
