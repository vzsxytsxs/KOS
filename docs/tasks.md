# KOS Tasks

A task manager (`shell/tasks`, C++): what is using the PC. `KosTasks.exe` is one file with no .NET. It doesn't need KOS Engine, asks for
no administrator rights, installs no driver and makes no network connection of its own. What it decides without a window (reading Windows' process
list, the CPU and GPU arithmetic, the groups, the tree, the order, the search) also builds as `KosTasksCore.dll`, which the xUnit tests
load (`KosTasksCoreTests`).

It is installed by default (a part of KOS Setup of its own, `tasks`) with a shortcut in the Start menu, which `KosTasks.exe --register`
writes and `--unregister` takes back. Windows' own Task Manager stays as it is, unless you choose otherwise ([below](#in-place-of-windows-task-manager)).

## The window

Black, with menus and tabs at the top, a chart of each color, cells from dark yellow to orange, a status column, and "Fewer details" at the
foot (the apps' names alone, in a small window). **Options** keeps the window on top; the views, the columns and the sorting are in the
**View** menu. English and Portuguese, as KOS is set.

## Processes

Each row has the process's CPU (a share of the whole processor), memory (its private working set), GPU (its busiest engine, not the sum of
all of them), video memory and, for an administrator, disk and network. **Columns** chooses which are shown (also PID, threads, handles, user and path) and has the sorting for the
keyboard; a click on a column's name sorts by it, a second one the other way.

- **Grouped**: Apps, Background, Windows. An app is a process with a window, with the processes it opened inside it; closed, its row adds
  them up. When the window belongs to a helper in the program's own folder, the app is the program. File Explorer opens nearly everything,
  so it is nobody's parent here; with a folder open it is an app, alone. The desktop's own pieces (the start menu, the quick settings) are
  never apps. A game in a Steam library is its own app, not a piece of Steam. **Windows** has what the PC or the desktop stops without
  (the kernel's own, csrss, wininit, winlogon, services, lsass, svchost, dwm, sihost, explorer, from Windows' folder); a driver's service,
  conhost or a COM server is in the background, though its file is in Windows' folder too.
  A program moves to Apps as soon as its window shows (Windows tells KOS Tasks that a window appeared; nothing goes into another
  program for it), except while the mouse is over the list, which holds still.
- **Tree**: who opened whom. Windows gives the number of a closed process to a new one, so a parent counts only when it is older than its
  child.
- **Disk** is what the process had read from and written to the disks, what Windows wrote later on its behalf included; **Network** is what it sent and
  received over TCP and UDP, both IPs, a second late (Windows takes up to half a second to tell). Windows tells only an administrator: without those rights both columns are off, and when shown they have a
  shield and a dash, and a click on the name offers to restart KOS Tasks as an administrator.
- Each `svchost` shows the services it runs.
- **Search** looks in the name, the number, the path and the services.
- **The list holds still under the mouse**: only the numbers change. A process that closes stays in its place, dimmed, and new ones wait
  (the line over the list counts them). It sorts again when the mouse leaves. Holding Ctrl pauses everything. While a screen reader is
  on and the keyboard is in the list, the order holds too, and F5 sorts.

| Key | What it does |
| --- | --- |
| Up, Down, letters | Move in the list |
| Right, Left, Enter | Open and close a row; Left on a closed one goes to the row it is in |
| Ctrl+F, Esc | Search, and clear the search |
| Ctrl+Tab | The next page |
| Menu key, Delete | The row's menu; end task |
| Alt | The menus |
| Ctrl+C | Copy the chosen process's name, number and path |
| F5 | Sort now |
| Tab | The next part of the window |

The list, the tabs and the buttons are Windows' own controls, drawn by KOS: screen readers read them as any Windows list (a row says
whether it is expanded and how deep it is).

## Performance

The last 60 seconds of the processor, the memory, each disk, each connected network adapter and each graphics card (a VPN's traffic is in
the adapter it goes through). While the window is minimized only what the charts show is read, so they have
no hole.

**A click on the chart** (or the arrow keys on it) chooses a second: a box says when it was, how high the chart was and the six programs that used the
most of it then, each with all its processes, also the ones that closed since. Holding the button down moves along the chart; Esc or a click outside
closes the box. It covers the chart's 60 seconds and is only in memory. For seconds when the window was minimized it says that who used it wasn't
kept, and for the disk and the network it needs an administrator. With several disks, adapters or cards the programs' numbers are of all of them
together. A process that started and closed between two readings (one a second) isn't seen.

Each page says what the processor is (sockets, cores, caches), how the memory is divided (in use, changed, standby,
free) and what is in its slots, a second chart with a disk's reads and writes or a card's memory, what a network adapter sends (dashed) and
receives, and a button that opens Windows' Resource Monitor.

A right click on the processor's chart (or the View menu) changes it to one chart for each logical processor. Where a processor has more than
one kind of core, each has a sign: P-core, E-core or LP E-core on a hybrid Intel; the CCD on a Ryzen with more than one, and V-Cache on the
one with the stacked cache (64 MB or more). On a Ryzen whose caches are under 32 MB each (the 3000 series, some laptops) the number is the
CCX's. The rules are KOS Governor's, so both call a core the same.

## Startup

What starts with Windows, as Windows' own list has it: the Run keys (this user's, all users', the 32-bit ones), the two Startup folders and
the Store apps' tasks. It is read on a thread of its own once the processes are on screen with their numbers, and again when the page is
opened. **Enable** and **Disable** write Windows' own mark (`StartupApproved`, or a Store task's `State`), as KOS Toolbox's Startup page does,
and read it back; an entry is never deleted. All users' entries need administrator rights. RunOnce, scheduled tasks and services aren't here:
KOS Toolbox has them, and services have [a page](#services).

## Services

Every Windows service, with its process, name, state, startup type and the `svchost` group it is in; read again each second while the page is shown.
**Start**, **Stop** and **Restart** are in the menu and at the foot (an administrator's right). A service that doesn't take a stop is gray, and so is
one whose process is an anti-cheat's; when other services need it, Windows refuses and says so.

**Startup type** in the menu sets *Automatic*, *Automatic (delayed)*, *Manual* or *Disabled* through the service manager (an administrator's right
too), and the list then shows what is read back from Windows. *Disabled* asks first, with the service's name and its type until now; a running service goes on until it is stopped. An anti-cheat's
is gray, stopped too (known by the program it is registered with). *Disabled* is gray on Microsoft Defender's services and on `BFE` (the firewall's
engine), and *Manual* on `WinDefend`: KOS Toolbox has its own entries for them. When Windows refuses a change, its error is shown and
nothing is written to the registry instead. The type and the delay are two writes: if only the second fails, the new type stays. Nothing is saved to undo it: KOS Toolbox has snapshots (Services), and the menu opens Windows' own list.

## In place of Windows' Task Manager

KOS Toolbox › Tweaks › System › *KOS Tasks as the Task Manager*. On, Ctrl+Shift+Esc, the taskbar's menu and everything else that starts `taskmgr.exe`
open KOS Tasks. It is off until you turn it on: the image, a new install and *Apply KOS defaults* leave the task manager as it is.

- It is Windows' own way to start another program instead: the value `Debugger` of
  `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\taskmgr.exe`. No file of Windows is changed, and no other program is removed.
- What was in that value before (another program, or nothing) is kept in `HKLM\SOFTWARE\TheKOS\TaskManager` and comes back when it is turned off. If that
  program's file is gone by then, Windows' own Task Manager opens.
- It leads only to the `KosTasks.exe` in `Program Files\KOS\tasks`, and only when nobody but an administrator can change that file or its folder.
- There is always a task manager: removing KOS Tasks turns it off first; if its file disappears, KOS Engine turns it off after a minute; and if KOS Tasks
  can't open its window, it opens Windows' own. With the file gone and KOS Engine not running, turn it off in KOS Toolbox.
- The image's script *Taskmgr Enable-Disable* writes the same value. What it writes later stands, and KOS Toolbox then shows this entry as off.

**File** has *Run new task* (Windows' own Run box; what it starts has KOS Tasks' rights) and *Open Windows' Task Manager*, which works also while KOS Tasks is in its
place.

## Details

One row a process, with 46 columns to choose from (right click on a column's name, or the View menu): among them context switches and
their change since the last reading, page faults, reads and writes, cycles, commit size, base priority, architecture and image path. The
columns can be dragged and resized, and stay as they were left. "I/O" counts everything a program reads and writes, the network and
Windows' cache included, as in Windows' own.

## What it can do to a process

Right click (or the menu key) on a row, Delete, or the button at the foot: end task, end process tree, suspend and resume, priority,
affinity, efficiency mode, open the file's folder, search the web for its name, properties. On the Processes page, ending an app's row ends
everything in it. The search opens the browser at Bing with the program's name, which is the only thing that leaves the PC.

- It asks first where Windows does (ending from the Details page or a tree, a priority, the efficiency mode), and when an app's row has other
  programs the app opened: they are named. A tree with a process that can't be ended is left whole.
- Before each action the process is opened with the least right it needs, and its start time is compared: a number Windows gave to
  another program meanwhile is never touched.
- A process Windows stops without (its critical flag) is refused; the kernel's own have nothing to choose.
- What was set is read back; when Windows kept another value (Realtime without administrator rights), it says so.
- An anti-cheat's processes are only listed (known by the file's name; one in a user's own folder doesn't count). With [anti-cheat compatibility](anticheat.md) on, so are games: what runs from the folders the
  known stores use, so a game installed anywhere else isn't recognized.
- Without administrator rights, what Windows refuses offers to restart KOS Tasks as an administrator (also in the File menu).

## Where the numbers come from

| What | From |
| --- | --- |
| Processes, times, memory, paths | `NtQuerySystemInformation` |
| GPU, video memory, disks, processor speed | Windows' performance counters (PDH) |
| Video memory of each process | the same counters' `Local Usage`, never above `Dedicated Usage`: what Windows' Task Manager showed for every program compared but csrss.exe (0 there). `Dedicated Usage` alone can be wrong (dwm.exe with 4.2 GB on a card with 0.3 GB in use) |
| Processor's cores and caches, memory slots | `GetLogicalProcessorInformationEx`; the firmware's table (`GetSystemFirmwareTable`), read once |
| GPU temperature | the graphics driver, through Windows (`D3DKMTQueryAdapterInfo`); not shown when the driver gives none |
| Services | the service manager |
| Disk of each process | `NtQuerySystemInformation`, the longer records an administrator gets |
| Network of each process | Windows' network events (ETW, `Microsoft-Windows-Kernel-Network`), an administrator's right, only while the window is on screen: who and how many bytes; the addresses in them aren't read. Any program could send Windows made-up ones: the numbers are to look at, not proof |
| User | `WTSEnumerateProcesses`: without administrator rights Windows gives only some, and the others stay empty |
| Network adapters | `GetIfTable2` and `GetAdaptersAddresses` (counters and addresses only; no socket) |
| Names and icons | each program's file, on this PC's drives only |

**It opens no process to show it**: only an action the user asks for does, and the row's menu (to mark its priority). They are all in one
file (`Actions.cpp`), and a test holds that. A game an anti-cheat protects is listed from the same system tables as everything else.

If KOS Tasks is ended by force, Windows keeps its session of network events until KOS Tasks opens again (as an administrator) or the PC restarts, and
may hold events in a file only an administrator can read (`System32\LogFiles\WMI\RtBackup`). Closed normally, nothing stays.

The menu bar is black through two messages Windows sends a window with a menu but doesn't document; without them it would only be
light again.

Settings (columns, sorting, view, window place, always on top) are in `HKCU\Software\TheKOS\Tasks`. The language is KOS's (`HKCU\Software\TheKOS`,
`Language`); every text is in `shell/tasks/Text.h`.
