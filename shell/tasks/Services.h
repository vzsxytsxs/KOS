#pragma once
// Windows' services: what they are, whether they run, and starting or stopping one, or changing how it starts, when the user asks.
#include <windows.h>
#include <string>
#include <vector>

namespace KosTasks
{
    struct ServiceItem
    {
        std::wstring Name, Title, About, Group, File; // Title: its name for people. Group: the svchost it shares. File: the program it is registered with
        DWORD State = 0, Start = SERVICE_NO_CHANGE, Pid = 0; // Start: SERVICE_NO_CHANGE when Windows doesn't say
        bool Delayed = false, CanStop = false;
        bool Running() const { return State != SERVICE_STOPPED; }
    };
    /// Whether the user may: path is the file of the process it runs in; an anti-cheat's is left alone, as the process itself is.
    bool CanStart(const ServiceItem& s);
    bool CanStop(const ServiceItem& s, const std::wstring& path);
    /// One that wouldn't start again isn't stopped for that.
    bool CanRestart(const ServiceItem& s, const std::wstring& path);
    bool OfAntiCheat(const ServiceItem& s, const std::wstring& path);
    /// How it starts: also not a stopped anti-cheat's, known by its registered program.
    bool CanSetStart(const ServiceItem& s, const std::wstring& path);
    /// Whether KOS Tasks sets this type on it: Defender's services and the filtering engine (the firewall) aren't turned off here.
    bool MayStartAs(const std::wstring& name, DWORD start);
    /// known: an earlier reading, whose texts and start types are kept; empty reads everything. For a thread of its own.
    std::vector<ServiceItem> ReadServices(const std::vector<ServiceItem>& known);
    enum class ServiceDo { Start, Stop, Restart };
    /// Asks and waits until it is done (at most 30 seconds). 0, or Windows' error. For a thread of its own.
    DWORD ChangeService(const std::wstring& name, ServiceDo what);
    /// start: SERVICE_AUTO_START (delayed or not), SERVICE_DEMAND_START or SERVICE_DISABLED. Read back: 0, ErrorNotKept, ErrorCritical (left alone) or Windows' error. For a thread of its own.
    DWORD SetServiceStart(const std::wstring& name, DWORD start, bool delayed);
    /// Whether the delay has to be written too: Windows keeps an old one when the type changes, and refuses it on some services.
    bool MustSetDelay(const ServiceItem& before, DWORD start, bool delayed);
    /// Whether what was read back is what was asked; the delay says nothing on a service that isn't automatic.
    bool StartsAs(const ServiceItem& now, DWORD start, bool delayed);
    /// The program of a service's command line, its variables filled in.
    std::wstring RegisteredProgram(const std::wstring& command);
    /// The "-k" group of a svchost's command line.
    std::wstring GroupOf(const std::wstring& command);
}
