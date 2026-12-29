# Director bench

A made-up game that measures a **thread director** (a program that gives a game's busy threads processor cores of their own) from the outside: none, KOS's or any other, one at a time. It doesn't know which one is on. Development tool: it isn't shipped or published.

A frame goes through a main thread (logic, then tasks handed to worker threads and waited for), in some scenarios a render thread, and a thread that presents it. The work is a fixed sum, not a fixed time, so a thread that loses the processor makes the frame slower. No thread has a name. The background is another process, started as if by whatever started the bench.

## Scenarios

Written before the first measurement; they don't change after it (a new one gets a new letter). N = physical cores; the times are for a free core, calibrated once per PC.

| | Game | Background | What a good director should do |
|---|---|---|---|
| A | main 4 ms, present 1 ms, N-2 tasks of 1 ms | none | no difference: what it costs |
| B | as A | N threads, always busy | help |
| C | as A | N threads, 5 ms every 20 ms | help the 1 % and 0.1 % lows |
| D | main 4 ms, then render 4 ms, present 1 ms | N/2 threads, always busy | help |
| E | N threads of 3 ms, all alike | none | not help, and not hurt |
| F | main 3 ms, 2N tasks of 2 ms | none | not help; taking a core away can hurt |
| G | as A, with the GPU at its limit (12 ms a frame) | none | no difference |
| H | as D; halfway another thread becomes the main one, and the old one stays open, idle | N/2 threads, always busy | help before and after; how long it takes to follow |

A run is 30 s, the first 8 left out. Five pairs per scenario, without and with the director, alternating which goes first. **A difference counts only when all five pairs go the same way and the median is over 2 %** (`compare.ps1`). Report every scenario, also the ones a director loses.

## Measuring

1. Restart the PC, close everything, and turn every director off, KOS's gamemode included. Don't use the PC while it runs: about 45 minutes for all eight, or choose some with `-Scenarios`.
2. In this folder: `.\build.cmd` (needs the Visual Studio C++ build tools), then `bin\director-bench.exe selftest` (no window).
3. Measure one director:
   - **KOS's**, in a PowerShell run as administrator:
     ```powershell
     dotnet build kos-director -c Release -o bin\kos-director
     mkdir results; bin\kos-director\kos-director.exe interrupts results\interrupts.json
     .\run.ps1 -Name kos-auto -Threads 0 -With .\kos-director.ps1
     ```
     `-Threads 0` is Automatic, what KOS ships: one thread with up to 6 cores for the game, two with more. Give 1 to 4 to compare with another director that is set to the same number.
     With `$env:KOS_DIRECTOR_FRAME = '1'` (and another name) it also prefers the thread that delivers the frames.
   - **One that picks games by program name**: tell it that `director-bench-on.exe` is a game and `director-bench.exe` isn't, then `.\run.ps1 -Name other-2 -Threads 2 -ByName`. Use the same number of threads as in the one it is compared with.

`results\<name>.log` has every run: average FPS, 1 % and 0.1 % lows, the share of its work each thread did on each processor, and whether something placed the bench's threads. `<name>.csv` has the numbers `compare.ps1` reads.

It stops by itself when the numbers would mean nothing: the director does nothing in the short check before a scenario, something places the threads in a run without the director (another one is on), the window is closed, the background stops, KOS's director fails, no frame was drawn, the window is minimised or Windows says it can't be seen, or the graphics device is lost.

## Limits

- One PC and made-up work: a result says how a director behaves in these eight situations, not in a real game.
- KOS's director runs here without the engine, with the settings KOS ships except what `-Threads` and `KOS_DIRECTOR_FRAME` change. If it is killed, the programs it moved or lowered stay so until they, or Windows, start again: restart the PC.
- CI doesn't build it.
- Up to 64 processors.
