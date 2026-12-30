#pragma once
// What KOS Tasks does to a process, only when the user asks: the one file of it that opens another process, each time with the least right
// the action needs, and only after the process is seen to be the same one (its start time, not its number alone).
#include <windows.h>
#include <string>
#include <vector>
#include "Details.h"

namespace KosTasks
{
    constexpr DWORD ErrorGone = 0xE0000001, ErrorCritical = 0xE0000002, ErrorNotKept = 0xE0000003, ErrorThrottlingOff = 0xE0000004; // it ended meanwhile; Windows stops without it; Windows didn't take the value; power throttling is off on this PC

    /// Every process now, without the paths.
    std::vector<Process> ProcessesNow();

    /// All of them give 0 or why not: one of the errors above, or Windows'.
    DWORD End(const Key& id);
    DWORD Suspend(const Key& id, bool suspend);
    /// What can be read of it, for the menu's marks. False when it can't be opened even for that.
    struct Now { DWORD Priority = 0; bool Efficient = false; DWORD_PTR Affinity = 0, System = 0; };
    DWORD Read(const Key& id, Now& now);
    /// now: what Windows says after it was set.
    DWORD SetPriority(const Key& id, DWORD priority, DWORD& now);
    DWORD SetAffinity(const Key& id, DWORD_PTR mask);
    DWORD SetEfficient(const Key& id, bool on);

    /// Whether ending it would be refused, without ending it: 0, or the error End would give.
    DWORD MayEnd(const Key& id);

    /// Opens a folder or an address with the user's own rights: as an administrator, Explorer is asked to do it, because what opens them is
    /// set where any program of the user can write.
    bool OpenFolderOf(const std::wstring& path);
    bool OpenAddress(const std::wstring& address);
    void ShowProperties(HWND window, const std::wstring& path);
    /// Windows' own Task Manager, even when it leads here; and Windows' "Run" box, whose program starts with this one's rights.
    bool OpenWindowsTaskManager();
    void RunNewTask(HWND window);
    /// Windows' list of services, where how one starts is changed too.
    void OpenServices(HWND window);
    bool IsElevated();
    /// The same program again, as an administrator. False when the user said no.
    bool StartElevated(HWND window, const wchar_t* arguments);
}
