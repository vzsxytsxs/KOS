# KOS Tasks

A task manager (`shell/tasks`, C++): what is using the PC. `KosTasks.exe` is one file with no .NET. It doesn't need KOS Engine, asks for
no administrator rights, installs no driver and makes no network connection. What it decides without a window (reading Windows' process
list, the CPU and GPU arithmetic, the groups, the tree, the order, the search) also builds as `KosTasksCore.dll`, which the xUnit tests
load (`KosTasksCoreTests`).

It is installed by default (a part of KOS Setup of its own, `tasks`) with a shortcut in the Start menu, which `KosTasks.exe --register`
writes and `--unregister` takes back. Windows' own Task Manager stays as it is. This version only shows; it changes nothing.

## Styles

Three, chosen in **Options › Style** and kept (`HKCU\Software\TheKOS\Tasks`, `Style`):

| Style | What it is like |
| --- | --- |
| Classic (the default) | Menus and tabs at the top, tight rows, yellow to orange cells, a chart of each color. Always light |
| Rounded | The pages in a rail with their names, the search in a band of its own, round corners, blue cells. Follows Windows' light or dark app mode |
| Compact | A narrow rail of icons, the title, the search and the buttons in one band, warm cells. Follows Windows' app mode too |

They change how it looks and where things are, never what it shows. **Options** also keeps the window on top. In Classic, the views, the
columns and the sorting are in the **View** menu; in the other two they are buttons.

## Processes

Each row has the process's CPU (a share of the whole processor), memory (its private working set), GPU (its busiest engine, not the sum of
all of them) and video memory. **Columns** chooses which are shown (also PID, threads, handles, user and path) and has the sorting for the
keyboard; a click on a column's name sorts by it, a second one the other way.

- **Grouped**: Apps, Background, Windows. An app is a process with a window, with the processes it opened inside it; closed, its row adds
  them up. When the window belongs to a helper in the program's own folder, the app is the program. File Explorer opens nearly everything,
  so it is nobody's app. A game in a Steam library is its own app, not a piece of Steam. The Windows
  group is about where a program runs from (Windows' folder, without the parts of it any user can write to): it doesn't prove who made it.
  A program moves to Apps as soon as its window shows (Windows tells KOS Tasks that a window appeared; nothing goes into another
  program for it), except while the mouse is over the list, which holds still.
- **Tree**: who opened whom. Windows gives the number of a closed process to a new one, so a parent counts only when it is older than its
  child.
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
| Ctrl+Tab | Processes, Performance |
| Alt | The menus (Classic) |
| Ctrl+C | Copy the chosen process's name, number and path |
| F5 | Sort now |
| Tab | The next part of the window |

The list, the tabs and the buttons are Windows' own controls, drawn by KOS: screen readers read them as any Windows list (a row says
whether it is expanded and how deep it is).

## Performance

The last 60 seconds of the processor, the memory, each disk, each connected network adapter and each graphics card (a VPN's traffic is in
the adapter it goes through). While the window is minimized nothing is read, and the chart shows the break.

## Where the numbers come from

| What | From |
| --- | --- |
| Processes, times, memory, paths | `NtQuerySystemInformation` |
| GPU, video memory, disks, processor speed | Windows' performance counters (PDH) |
| GPU temperature | the graphics driver, through Windows (`D3DKMTQueryAdapterInfo`); not shown when the driver gives none |
| Services of a svchost | the service manager |
| User | `WTSEnumerateProcesses`: without administrator rights Windows gives only some, and the others stay empty |
| Network adapters | `GetIfTable2` (counters only; no socket) |
| Names and icons | each program's file, on this PC's drives only |

**It opens no other process**, not even to read it: there is no `OpenProcess` in the code, and a test holds that. A game an anti-cheat
protects is listed from the same system tables as everything else.

Settings (style, columns, sorting, view, window place, always on top) are in `HKCU\Software\TheKOS\Tasks`. The language is KOS's (`HKCU\Software\TheKOS`,
`Language`); every text is in `shell/tasks/Text.h`.
