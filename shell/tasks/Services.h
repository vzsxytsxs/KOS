#pragma once
// Windows' services: what they are, whether they run, and starting or stopping one when the user asks. How one starts with Windows is only shown: KOS Toolbox changes it.
#include <windows.h>
#include <string>
#include <vector>

namespace KosTasks
{
    struct ServiceItem
    {
        std::wstring Name, Title, About, Group; // Title: its name for people. Group: the svchost it shares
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
    /// known: an earlier reading, whose texts and start types are kept; empty reads everything. For a thread of its own.
    std::vector<ServiceItem> ReadServices(const std::vector<ServiceItem>& known);
    enum class ServiceDo { Start, Stop, Restart };
    /// Asks and waits until it is done (at most 30 seconds). 0, or Windows' error. For a thread of its own.
    DWORD ChangeService(const std::wstring& name, ServiceDo what);
    /// The "-k" group of a svchost's command line.
    std::wstring GroupOf(const std::wstring& command);
}
