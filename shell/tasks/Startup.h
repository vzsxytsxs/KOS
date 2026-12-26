#pragma once
// What starts with Windows, as Windows' own list has it: the Run keys, the two Startup folders and the Store apps' tasks. On and off is
// Windows' own mark (StartupApproved, or the task's State); an entry is never deleted. The same rules as KOS Toolbox's Startup page.
#include <windows.h>
#include <string>
#include <vector>

namespace KosTasks
{
    struct StartupItem
    {
        enum class From { User, Machine, Machine32, UserFolder, MachineFolder, Store } Where = From::User;
        std::wstring Value;                 // the registry value's, the file's or the task's name
        std::wstring Package;               // a Store app's family name
        std::wstring Name, Command, Path;   // Path: the program, when it is found
        bool On = true, Known = true;       // Known: its mark was understood; when not, it can't be changed
        bool Policy = false;                // set by the PC's administrator
        bool NeedsAdministrator() const { return Where == From::Machine || Where == From::Machine32 || Where == From::MachineFolder; }
    };
    /// Reads files and the registry: for a thread of its own.
    std::vector<StartupItem> ReadStartup();
    /// Writes the mark and reads it back. 0, or Windows' error.
    LONG SetStartup(const StartupItem& item, bool on);
}
