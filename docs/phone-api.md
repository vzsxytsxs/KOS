# Phone API (KOS Engine)

KOS Engine can answer the KOS phone app ([phone-app.md](phone-app.md)) on the local network: the PC's readings, gamemode on and off, and the Governor profile. It is **off by default** and turned on in KOS Toolbox, **Settings › Phone**. Off, the engine has no socket, no thread and no timer for it: it only looks at the API's state file when it starts and when the toolbox signals a change.

## Turning it on and off

**Turn on** (KOS Toolbox, as administrator) refuses, with the reason, when KOS Engine isn't installed in Program Files (owned by SYSTEM or Administrators: the rule must name it; a rule for any program is never made), when the PC has no local network, or when its only networks are ones Windows calls **Public** (a café's or hotel's Wi-Fi; set the home network to Private in Windows' settings). Otherwise it:

1. makes the engine's certificate once (ECDSA P-256, self-signed, ten years) in `%ProgramData%\TheKOS\Phone\engine-cert.pfx`, created readable by SYSTEM and Administrators only (only administrators write the folder and users can read it; the certificate file they can't);
2. saves `Enabled` in `%ProgramData%\TheKOS\Phone\phone.json` with a new pairing code (it holds only hashes of the code and tokens; written readable by SYSTEM and Administrators only, so KOS Toolbox shows the page only when it runs as administrator);
3. adds a **KOS Firewall rule** `KOS Phone API`: inbound TCP on the API's port (47913), from this PC's local networks that Windows calls Private or Domain (their addresses at that moment, e.g. `192.168.1.0/24`; Public ones and adapters with no network category, such as a VM's host-only adapter, are left out), to `KosEngine.exe` in Program Files; when the Windows Firewall service runs, the same opening as a Windows Firewall rule with `remoteip=localsubnet profile=private,domain program=<KosEngine.exe>` (netsh);
4. wakes KOS Engine, which opens the port; the page reads back that the port listens and the rule is in KOS Firewall's filters, and says so in a toast.

**Turn off** saves `Enabled = false`, drops the pairing code, removes both firewall rules (even when the state can't be saved, and Windows Firewall's even when KOS Firewall's config can't be changed) and wakes the engine, which closes the port and every connection; the page reads back that the port is closed and the rule gone. Paired phones are kept (revoke them one by one on the page); they can't connect while it is off. Uninstalling KOS removes Windows Firewall's rule and the `Phone` folder too.

A new address on the same network needs nothing: the engine answers on all of the PC's addresses, the firewall rules name the network and the app finds the PC by its certificate ([phone-app.md](phone-app.md)). Moving the PC to another network: turn the API off and on (the KOS Firewall rule follows the networks of that moment); paired phones stay paired.

The toolbox and the engine take turns on `phone.json` through `phone.lock`, a file in the same folder; both files can be opened by SYSTEM and Administrators only (a program of the user can't hold either open to stall pairing or turning off).

## Pairing and tokens

- The QR code holds `kos://pair?h=<PC addresses>&p=<port>&f=<certificate SHA-256>&c=<code>`. The code is 128 random bits, **works once**, for **five minutes**, and is dropped after five wrong answers; only its SHA-256 is saved.
- The phone pins the certificate's SHA-256 from the QR code: a TLS server with any other certificate is refused, so nobody on the network can stand in for the PC.
- A paired phone gets its own token (256 random bits). The PC keeps only its SHA-256. The token **expires 30 days after its last use** (each connection moves the date); an expired token is refused and the phone has to pair again. At most 8 phones.
- **Revoke** on the page deletes the phone and closes its connection at once.

## The connection

TLS 1.2 or 1.3 over TCP, port 47913, one JSON object per line (UTF-8). One connection stays open while the app is in front: once signed in, the app pings every 15 s so a quiet connection isn't closed at the 45 s limit.

| From the phone | Meaning |
|---|---|
| `{"t":"pair","n":1,"code":"…","name":"Pixel 8"}` | Pair with the QR code's code (the name is cleaned: letters, digits, a few signs, 40 characters) |
| `{"t":"auth","n":1,"id":"…","token":"…"}` | Sign in with the phone's token |
| `{"t":"gamemode","n":2,"on":true}` | Gamemode on or off (not a toggle: two presses can't cancel each other) |
| `{"t":"profile","n":3,"index":1}` | Make Governor profile 1 the active one (checked against the profiles there are) |
| `{"t":"deck","n":5,"id":"aB3xY9_k","hold":false}` | Press a Stream Deck button: only its **id** (see [Stream Deck](#stream-deck)) |
| `{"t":"option","n":6,"key":"threadDirector","value":0}` | Change one gamemode or thread director option of the active profile (see [Gamemode options](#gamemode-options)) |
| `{"t":"devices","n":7}` | Read the supported peripherals now (answered `devices`) |
| `{"t":"device","n":8,"id":"1A2B3C4D5E6F","key":"dpi","value":1600}` | Change one peripheral setting (`dpi`, `polling`, `profile`, `lighting` with the effect 0–3 and `color`, `brightness`); see [Peripherals and lighting](#peripherals-and-lighting) |
| `{"t":"term-open","n":9,"pin":"…"}` | Open the terminal with the PIN set in the toolbox (see [Terminal](#terminal)) |
| `{"t":"term-in","n":10,"text":"dir"}` | One line typed in the terminal (at most 900 characters, no control characters but tab) |
| `{"t":"term-close","n":11}` | Close the terminal |
| `{"t":"ping","n":4}` | Keep the connection (answered `pong`) |

The list is **closed**: nothing else is taken (no path, no file), and the phone never names a program, and every field is checked as untrusted input. The one exception is the [terminal](#terminal), off by default: a line typed there is run by `cmd.exe` as the logged-in user, without administrator rights (with UAC off the account itself is a full administrator's, so the terminal amounts to administrator access: see there), and only after the toolbox turned it on, allowed that phone and set a PIN. Before signing in, only `pair` and `auth`; anything else is refused and the connection closed. A signed-in phone that sends anything else gets `unknown-action` and is disconnected.

| From the PC | Meaning |
|---|---|
| `paired` (`id`, `token`) | Paired: the phone saves them |
| `hello` (`v`: protocol version, `pc`: the PC's name, `optionTexts`: each gamemode option's `key`, `group`, `name` and `help` as KOS Governor's Gamemode page shows them, from Txt) | Signed in. The app shows the PC's option texts and keeps its own copy only for a PC that doesn't send them; the keys never change with the texts |
| `state` | The readings: **only what changed** since the last line on that connection. `cpu`, `gpu` (%), `cpuTemp`, `gpuTemp` (°C), `ramUsedMb`, `ramTotalMb`, `fps`, `frameTimeUs` (the game's last frame time from RTSS, µs), `vramUsedMb`, `vramTotalMb`, `gpuClockMhz`, `gamemode`, `profile`, `profiles`, `game`, `gameProfile` (the profile of the game that turned gamemode on with settings of its own; "" = the active profile), `hung`, `running` (the ids of the Stream Deck buttons whose program runs), `director` (what the thread director does now: `active`, `game`, `cores`, `widened`, `load` %, the 8 busiest `threads` with `busy` %, their own core `cpu` or -1 and the `decision`, `moved`, `lowered`, the last 5 `history` lines, `widenAt` % and `widenSeconds` with the `hotSeconds` counted so far, and `grid`: each logical processor's `cpu`, `role` (Game, Own, Free, Avoided, Other), `busy` % and `thread`, as KOS Governor's Director page shows them, at most 128), `options` (name → value) and `held` (options on but held off by anti-cheat compatibility); -1 or "" = unknown |
| `deck` (`deck`: `id`, `name`, `icon`) | The Stream Deck's buttons, right after `hello` and again when the toolbox changes them. `icon` is a PNG (base64, at most 16 KB); never the program or its arguments |
| `devices` / `device` (`devices`) | The supported peripherals (the answer to `devices`), or the one just changed, read back; `battery` % and `charging` for a device that reports a battery |
| `term-out` (`text`) | The terminal's output as it comes (UTF-8) |
| `term-end` (`error`: `closed`, `idle`, `off`, `exited`, `disconnected`) | The terminal ended, and why |
| `ok` / `error` (`n` echoed) | The answer to a request; `error` holds a code (`pair-code`, `pair-expired`, `pair-closed`, `full`, `auth`, `expired`, `not-signed-in`, `bad-request`, `unknown-action`, `profile`, `deck-unknown`, `deck-missing`, `deck-needs-admin`, `deck-no-window`, `deck-not-running`, `deck-invalid`, `deck-failed`, `option`, `device-unknown`, `device-refused`, `device-dock-battery`, `device-failed`, `term-off`, `term-not-allowed`, `term-no-pin`, `term-pin`, `term-locked`, `term-busy`, `term-closed`, `term-bad`, `term-history`, `term-failed`, `term-uac-off`, `term-admin-account`) |

The readings are taken once a second, and only while a phone is connected: CPU and memory from Windows, the GPU load from Windows' GPU engine counter (any NVIDIA, AMD or Intel card, the number Task Manager shows: the busiest engine, its processes added up), the GPU temperature of the first NVIDIA card through NVAPI (not NVML; NVAPI's load is used only when Windows has no GPU counter), the CPU temperature through PawnIO when it is installed, the frame rate of the game in front from RTSS's shared memory when RTSS runs, and whether that game's window stopped responding (Windows' own "not responding"). A gamemode or profile change is sent at once, not at the next second.

## Stream Deck

Buttons set up only in KOS Toolbox (Settings › Phone › Stream Deck): a name, a program (a full path to an `.exe` on this PC; no network share), optional arguments and an icon (the chosen image or, by default, the program's own, made into a 64 px PNG). At most 24, saved with the API's state in `phone.json` (SYSTEM and Administrators only). The phone gets each button's id, name and icon; it sends back only the id, and the engine runs the button it has saved under that id (any other field the phone sends is ignored).

- **Tap**: when the program doesn't run, KOS Engine opens it as the logged-in user and **never with administrator rights**: a copy of Explorer's token with the administrator groups made deny-only, the privileges cut to a standard user's and the integrity level set to medium. With UAC off (both KOS security profiles), Explorer's own token is a full administrator's, so it is always restricted; the program still runs as the same account, which with UAC off is an administrator's (a button only runs the program and arguments saved in the toolbox, so the phone can't choose what it does; the terminal, which with UAC off is administrator access, has its own switch and PIN). A program that requires administrator is refused by Windows (`deck-needs-admin`) or, with UAC off, runs without administrator rights; never elevated. When it runs, its visible top-level windows get `WM_CLOSE`, as clicking X does (it may ask to save).
- **Hold**: ends the program's processes (`TerminateProcess`).
- A button imported from a `.kosprofile` (`Unconfirmed`) is neither sent to the phone nor run (`deck-unknown`) until the user saves it on the Phone page.
- Only processes whose image is exactly that path, in the logged-in user's session, count as the program (opened, closed or ended); the phone shows a button lit while one runs.
- Each button is checked again before it runs (full local `.exe` path, no quotes or control characters, the file exists).

## Gamemode options

The phone may change these options of the active Governor profile (`autoGamemode` and `stopWindowsUpdate`, *No updates while you play*, are for every profile), and only these (a closed list of names, each with its own setter; values 0 or 1, `heavyThreads` 0 to 4, 0 = Automatic; an app from before Automatic shows no number chosen for 0 and still sends 1 to 4, and a PC from before it refuses 0): `autoGamemode`, `stopWindowsUpdate`, `stopSearch`, `transparencyOff`, `cStatesOff`, `cleanMemory`, `keepAwake`, `wifiLowLatency`, `restrainBackground`, `lowLatencyAudio`, `dwmMmcss`, `backgroundEfficiency`, `threadDirector`, `heavyThreads`, `moveBackground`, `normalizePriorities`, `avoidInterrupts`. A change goes the way KOS Governor's own does: the config is read, changed, validated and saved by `ConfigStore.Save`, and the engine reloads it; what gamemode then changes on the system is journaled and undone only where it is still as gamemode left it. Anti-cheat compatibility still holds the thread director and the memory clean off (`held`). The power plan, the game cores, RTSS and rules stay in KOS Governor.

## Peripherals and lighting

The mice, keyboards and docks the toolbox's Peripherals page supports, through the same drivers and the same writes: DPI, polling rate, onboard profile, lighting (off, static, breathing, spectrum and a colour) and brightness, each only where the device's driver writes it and the device reported it. Nothing is read until the phone asks (its Devices tab, or Refresh): no HID access in the readings loop. A device's id for the phone is the first 12 hex digits of the SHA-256 of its HID path (the path itself never leaves the PC).

- A value is taken only within what the device just reported: DPI between its minimum and maximum in its steps, a polling rate it lists, a profile it has, an effect it can set (not "other"), a colour 0x000000–0xFFFFFF, brightness 0–100 %. Then it is written as the Peripherals page writes it and read back (`device`).
- A Razer dock showing the mouse's battery keeps that light (`dockBattery: true`, as the engine's battery loop decides it: the Peripherals page's option, or gamemode's profile for the dock while gamemode is on). A lighting change is refused with `device-dock-battery`, never left to do nothing. A Razer dock whose battery colors follow the Peripherals page's option (always, except while gamemode's profile decides it for that dock) lists the setting `dockBattery`, and `device` with `key: "dockBattery"`, `value: 0` turns the option off (the ring gets back the effect stored in the dock), `value: 1` turns it on (the ring shows the mouse battery), saved as the toolbox saves it. Gamemode's profile stays the toolbox's.
- Gamemode's own peripheral changes stay journaled: gamemode off puts back only what is still as gamemode left it, so a value changed from the phone during gamemode stays (as one changed in the toolbox does).
- The toolbox's Peripherals page and the engine may talk to the same device at once; a change that collides fails (`device-failed`) and can be tried again.

## Terminal

A command prompt on the phone. **Off by default**, with its own switch in KOS Toolbox (Settings › Phone › Terminal), apart from the API's. Turning it on asks once first, in the toolbox's High-risk dialog (the user's request, 2026-12-14): it says what the allowed phones can then do, and, for the account signed in when it is asked: an administrator's with UAC off (restarted or not), that the terminal is administrator access to this PC; an administrator's with UAC on, that a UAC prompt approved later can give administrator rights to what it left behind and that turning UAC off makes it administrator access; a standard user's, that the switch is for the whole PC, so an administrator who signs in with UAC off gets administrator access through it. A no leaves it off. Turning it off never asks.

- **Which accounts.** A restricted token keeps cmd itself from administrator rights, but cmd still runs as the signed-in account, and on an administrator's account that is not a security boundary. The engine checks the account before any PIN is tried, and the toolbox shows the same check's answer:
  - a standard user's account with UAC on, or an administrator's with UAC at "Always notify" (elevating asks on the PC's own screen, which the phone can't answer): it opens, and cmd can't get administrator rights;
  - **UAC off** (`EnableLUA` a DWORD 0, as KOS's security profiles set it, and the PC restarted since: until then Explorer still has the split token, elevating silently, and the next case applies): **it opens** (the user's decision, 2026-12-13), and the toolbox shows a warning next to the terminal's switch. **With UAC off the terminal amounts to administrator access to this PC**: cmd itself runs restricted, but the account is a full administrator's, so anything cmd leaves for that account to run later (its Run key or Startup folder, a scheduled task, a program handed to Explorer) runs as a full administrator. Anyone with an allowed phone and the PIN has that;
  - an administrator's account with UAC on at any other level (`term-admin-account`): refused, because the filtered token still reaches its administrator half (`RunAs` elevates silently at "Never notify", and Windows' auto-elevating programs read settings the account can write at the default level);
  - UAC on but Explorer running elevated (the built-in Administrator, unfiltered) (`term-uac-off`, the code's old name): refused;
  - nobody signed in (`term-failed`).
- **Who**: only phones allowed one by one on their row in the toolbox (pairing alone isn't enough), with a PIN of 6 to 12 digits set in the toolbox. Only a salted hash is saved (PBKDF2-SHA256, 210 000 iterations, compared in constant time) in `phone.json` (SYSTEM and Administrators only). 5 wrong PINs lock that phone out of the terminal for 15 minutes; the count is saved, so reconnecting doesn't reset it, and a new PIN clears it. A wrong PIN also counts as a failure of the address (the limits below).
- **How it runs**: `cmd.exe /d` in a process of its own, never inside the engine, started as the logged-in user **without administrator rights** (the Stream Deck's restricted token: the administrator groups deny-only, a standard user's privileges, medium integrity), with no window, from the user's profile folder. Its input and output go through two named pipes with random names, openable only by that user, SYSTEM and Administrators; the engine checks the process at the other end is the one it started. Everything runs in a job object: closing the terminal ends cmd and every process started under it. **Limit:** what cmd hands to another service (a scheduled task, `start` through Explorer, a WMI process) isn't in the job and keeps running; it runs as the same account: a standard user's, or with UAC off a full administrator's.
- **How long**: it closes after 5 minutes without a line typed, when the phone closes it or disconnects, when the terminal is turned off, that phone is no longer allowed or the PIN is changed (at once, at the engine's wake), and when cmd exits. At most 2 terminals open at once (a third phone gets `term-busy`).
- **History**: every opening, wrong or locked-out PIN, line and close is written to `%ProgramData%\TheKOS\Phone\terminal-history.log` (time, phone, what; SYSTEM and Administrators only) **before** it runs. If it can't be written, nothing runs (`term-history`). Past 1 MB a file moves to `.1`, `.1` to `.2`, up to ten files (10 MB); only beyond that is the oldest dropped, and the engine logs it. Refusals that aren't PIN attempts (off, not allowed) aren't written, so they can't push older lines out. The toolbox shows the last 200 lines.
- Output is UTF-8 (`chcp 65001`). A program waiting for a key or showing a full-screen view (`more`, `edit`) waits until the terminal is closed: it is a line-by-line prompt, not a console.

## Games, power, sound, session summary, screenshot (protocol version 2)

`hello` carries `v: 2` and, new: `mac` (the MAC address, `AA:BB:CC:DD:EE:FF`, of the PC's network adapter the phone connected through; "" when unknown) and `power`, `shot` and `clip` (whether the toolbox's *Power from the phone*, *Screenshots* and *Save clip* switches are on; read at sign-in, so a change shows on the phone at its next connection). `state` adds `gameId` (the library id of the game that turned gamemode on, "" none). A phone app that knows only version 1 ignores the new fields.

| From the phone | Meaning |
|---|---|
| `{"t":"games","n":1}` | The game library (answered `games`: `games` = `id`, `name`, `launcher`, `lastPlayed` (Unix seconds, 0 = unknown), `profile` (the game's own Governor profile, "" = the active one); newest played first, at most 300). A game added by hand has the id `added:` and 12 hex digits of a SHA-256 of its library id (which holds the program's path): the path never leaves the PC |
| `{"t":"cover","n":2,"id":"steam:730"}` | One game's cover (answered `cover`: `id`, `image` = JPEG, base64, at most 240×360 px and 48 KB), made on the PC from the game's cover in the library (the user's own image, the launcher's cached cover, or one downloaded from the Steam store when that option is on) or the program's icon; `cover-none` when there is neither (the error carries `id` and `n` too) |
| `{"t":"play","n":3,"id":"steam:730"}` | Start a library game through its launcher, as the toolbox's Play does (`game-unknown`, `game-failed`) |
| `{"t":"power","n":4,"action":"lock"}` | `shutdown`, `restart`, `sleep` or `lock`. Refused with `power-off` unless *Power from the phone* is on in the toolbox (off by default); the app asks the user to hold the button first |
| `{"t":"audio","n":5}` | The sound now (answered `audio`: `volume` 0–100, `muted`, `outputs` = `id`, `name`, `default`; `apps` = `id`, `name`, `volume`, `muted`, programs playing sound now, at most 24) |
| `{"t":"volume","n":6,"value":40}` / `{"t":"volume","n":6,"app":"…","value":40}` | The default output's volume, or one program's (0–100); answered `ok` then `audio` |
| `{"t":"mute","n":7,"value":1}` / with `"app"` | Mute (1) or unmute (0) the default output or one program; answered `ok` then `audio` |
| `{"t":"output","n":8,"id":"…"}` | Make that output the default (for every role, as Windows' sound settings do); answered `ok` then `audio` |
| `{"t":"media","n":9,"key":"playpause"}` | `playpause`, `next` or `previous`: the media key, as the keyboard sends it |
| `{"t":"shot","n":10}` | Take a screenshot now. Refused with `shot-off` unless *Screenshots* is on in the toolbox (off by default: a screenshot shows whatever is on the screen) (answered `shot`: `image` = JPEG, base64, at most 1600 px wide and 700 KB, `w`, `h`, `file` = the saved file's name) |
| `{"t":"clip","n":11}` | Save the instant replay's last seconds as an MP4 on the PC, as its save key does (answered `ok`; refused with `clip-off` unless *Save clip* is on in the toolbox (off by default: each clip takes disk space and, over the clip folder's limit, the oldest clips go), `replay-off`, `replay-not-recording` (on, but not recording now: gamemode off, or starting), `replay-unavailable`, `clip-busy` (at most one per clip length per phone, at least 15 s, across its connections) or `clip-limit` (at most 12 an hour from all phones together)). Nothing of the clip is sent to the phone. `state` carries `replay` (true while it records), and the app shows *Save clip* only then, and only when `hello` said `clip` |

| From the PC | Meaning |
|---|---|
| `session` (`game`, `minutes`, `fps`, `low1`, `cpuTemp`, `gpuTemp`, `summary`) | Gamemode turned off: the session's summary, sent once to the phones connected then (no push; a phone that isn't connected doesn't get it). `fps`/`low1` average and 1 % low of the once-a-second readings from RTSS when it measured the game, else -1; `cpuTemp`/`gpuTemp` the averages (°C, -1 unknown), as the game's history keeps them; `summary` the session report's one line. A session without a listed game has `game` "" and only `minutes` and `summary` |

Errors added: `game-unknown`, `game-failed`, `cover-none`, `power-off`, `power-failed`, `audio-unknown`, `audio-failed`, `shot-off`, `shot-failed`, `shot-busy`, `replay-off`, `replay-not-recording`, `replay-unavailable`, `clip-off`, `clip-busy`, `clip-limit`. A version 2 request with a value outside its list or range (a power action, a media key, a volume over 100, a mute other than 0/1, an id over 32 characters for sound or 128 for a game) is refused as `unknown-action` and the connection closed, like any request outside the closed list. Only the phone's lines are capped at 1024 bytes; the PC's `cover` and `shot` lines are longer (a screenshot about 1 MB of base64).

- **Games**: the phone sends only the library id; the PC looks it up in its own library (games.json) and starts the command the toolbox's Play starts, built from that id and checked again, as the signed-in user without administrator rights. Covers are made on request, one at a time per connection.
- **Power**: shutdown and restart go through Windows' own `InitiateShutdown` with a 0 s timeout and the reason "planned, other" (nothing forced: a program with unsaved work can hold it); sleep through `SetSuspendState`; lock through `LockWorkStation` (the engine runs on the user's desktop). The PC answers `ok` before it acts (after a shutdown or sleep there is no connection left to answer on), then `error` `power-failed` if Windows refused. Every power action is written to the engine's log with the phone's name.
- **Wake-on-LAN**: the app keeps the `mac` of `hello` with the pairing and, when the PC doesn't answer, can send the magic packet (6 × `FF` then the MAC 16 times) as UDP to port 9 of the local network's broadcast address (and of 255.255.255.255). It works only when the network adapter and the firmware allow waking (the toolbox's Phone page says whether the adapter's *Wake on Magic Packet* is on).
- **Sound**: Windows' own audio endpoints and sessions (`IMMDeviceEnumerator`, `IAudioEndpointVolume`, `IAudioSessionManager2`, `ISimpleAudioVolume`; the default output through the same interface Windows' sound settings use). An `id` is the first 12 hex digits of the SHA-256 of the endpoint id or of the program's path; nothing else about the PC leaves it.
- **Screenshot**: taken by the screenshot tool KOS Engine already has (the monitor the game in front is on, else the main one), saved where screenshots are saved, and sent only to the phone that asked, at most one every 3 s per phone (per paired phone, across all its connections).

## Writing on the PC (protocol version 3)

`hello` carries `v: 3`. While KOS couch mode on the PC has a text field open and in front (the games' name search), `state` carries `typing: true` and `typingLabel` (what the field is, in the PC's language); both go back to `false` and `""` when it closes. The app and the web page show a field of their own only then, and only for `v` 3 or later.

| From the phone | Meaning |
|---|---|
| `{"t":"type","n":12,"text":"zelda","enter":false}` | The whole text of the field (not a key press), and with `enter` true, confirm it (an empty text with `enter` confirms what the PC has and erases nothing). Answered `ok`, `type-closed` (no field open) or `type-busy` (four texts still waiting for the PC: that one is dropped) |

`text` is one line of at most 200 UTF-16 units: no control character (C0, DEL, C1, so no tab or line break), no U+2028 or U+2029, no surrogate without its pair (the whole line still fits the 1024 bytes). `text` or `enter` missing, or a text outside these limits, is refused as `unknown-action` and the connection closed. The text goes to couch mode's own field over the engine's pipe to the couch app and nowhere else: no key is sent to Windows (no `SendInput`), so it can't reach another program; it is not written to the log. It takes a paired, signed-in phone (app or web page), like every other request.

## The phone's panel (protocol version 4)

**The other way round:** the PC shows the phone. With *Phone panel* on in KOS Toolbox (Settings › Phone; off by default) and *Show on the PC* on in the app, a second panel opens beside KOS Start's quick panel ([shell.md](shell.md#kos-start)) with the phone's battery, notifications, what plays, *Find* and *Silence*. Android app only (never the web page), on the local network only, over the same TLS, pairing and token.

`hello` carries `v: 4` and `panel` (whether the toolbox's switch is on); `panel` (`panel`: true or false) says so again when it changes while the app is open. An older app ignores both; an app with an older engine finds no `panel` and never opens the connection below for long: it closes it and waits until the app, open, hears `panel: true`. (The app opens it only after an engine said `panel: true`, so an older one meets it only when the PC went back to an older KOS; that one takes it for the app itself until the app closes it, at its `hello`.)

**A connection of its own.** The app signs in a second time with `"link": true` in `auth`. That connection has the closed list below and nothing else (no gamemode, no terminal), gets no readings, Stream Deck or session summary, and **never starts the sensor readings**: those run only while the app is open in front. One per phone (a newer one replaces the older), at most 4 in all, apart from the 4 connections of open apps. With several phones, the panel shows the last one connected. Off in the toolbox, the engine answers `hello` with `panel: false` and closes; turned off while connected, it sends `panel: false` and closes at once.

| From the phone | Meaning |
|---|---|
| `{"t":"l-status","battery":64,"charging":true,"fullMin":40,"dnd":0,"ring":false,"notes":true}` | Its state: battery %, minutes until full (-1 when Android doesn't say; over 12 hours can't be true, some makers' Android gives a wrong number, and isn't shown), Do Not Disturb (1, 0, or -1: the app may not change it), ringing for *Find*, and whether the app may read notifications (false: the engine forgets the ones it had) |
| `{"t":"l-note","id":"…","app":"Chat","icon":"…","title":"…","text":"…","when":1766600000000,"clear":true,"reply":true}` | A notification, new or changed (the same `id` replaces it). `id` and `icon` are 16 hex digits (hashes made on the phone); app 40, title 100, text 1000 characters at most |
| `{"t":"l-gone","id":"…"}` | It is gone from the phone |
| `{"t":"l-icon","id":"…","image":"…"}` | An app's icon, once: a PNG of at most 96×96 and 8 KB, base64 |
| `{"t":"l-media","title":"…","artist":"…","playing":true,"next":true}` | What plays; an empty title and artist: nothing |
| `{"t":"l-done","n":3,"ok":true}` | What a request came to |
| `{"t":"pong"}`, `{"t":"ping","n":4}` | Still there |

| From the PC | Meaning |
|---|---|
| `l-ring` (`on`), `l-dnd` (`on`), `l-dismiss` (`id`), `l-clear`, `l-reply` (`id`, `text`, at most 500), `l-media` (`key`: `playpause`, `next`), each with `n` | What was clicked in the panel. `l-dismiss` and `l-reply` only for a notification this phone showed and marked `clear` or `reply` |
| `ping` | Once a minute. The PC asks, not the phone: a sleeping phone's timers stop, but a packet wakes it. Silent for 150 s, the phone is gone |

- **Untrusted input.** Every field must be there and within its limit, else `unknown-action` and the connection closes. Texts lose control characters, direction marks and broken surrogates. At most 50 notifications (the oldest go) and 60 icons; the engine checks an icon's PNG header and never decodes it.
- **Longer lines.** `MaxLine` stays 1024 bytes for everyone until signed in, and for the app's own connection always. Only a connection signed in with `link`, with the panel on, may send lines of up to 16 KB.
- **Pace.** 200 lines at once, then 20 a second; past that the engine stops reading and the rest waits in the phone. Changes reach KOS Start at most five times a second.
- **Private.** What a notification says is kept in the engine's and KosStart.exe's memory only while that phone is connected: never on disk, never in a log (`Panel_nothing_a_notification_says_reaches_the_log`). `phone.json` holds only the switch and the id of the phone connected (`PanelDevice`, for the toolbox's status line).
- **Gamemode.** While it is on, the engine gives KOS Start only how many notifications there are.

**Files, photos, copied text and calls (protocol version 5).** Four parts, each with its own switch in the app, off until it is turned on there. `l-status` carries `can`: the ones on and possible now (`files`, `photos`, `clip`, `calls`); a part not in it is refused both ways, and what it had shown goes. An app of version 4 sends no `can`; the app sends an engine of version 4 none of this.

| From the phone | Meaning |
|---|---|
| `l-photos` (`ids`, at most 4), `l-photo` (`id`, `image`: a JPEG of at most 11 KB) | The newest pictures, and each one's small copy, once |
| `l-call` (`id`, `title`, `decline`, `silence`, `silenced`) | Someone is calling (an empty `id`: nobody any more) |
| `l-text` (`text`, at most 4000) | A text the person sent: the app's button, or *Share* › *Copy on the PC* |
| `l-go`, `l-got` (`size`) | The file `n` may come; the bytes of it written so far |
| `l-send` (`name`, `size`), `l-data` (`data`) | The picture `n` that was asked for |

| From the PC | Meaning |
|---|---|
| `l-file` (`name`, `size`), `l-data` (`data`) | A file for Downloads/KOS |
| `l-get` (`id`), `l-got` (`size`) | Send that picture; the bytes of it the PC has |
| `l-stop` | The transfer `n` was stopped here (not answered) |
| `l-clip` (`text`, at most 20 000) | Put this on the phone's clipboard |
| `l-call` (`id`, `key`: `silence`, `decline`) | For the call the phone showed, only what it said may be done |

- **A transfer:** one file and one picture at a time, in parts of 48 KB, never more than eight ahead of what the other end has written: a slow phone or disk slows the other side, and what waits in the engine has a limit (the phone answers once for each part, and no more). A file is at most **2 GB**, a picture 100 MB. Only a part (`l-data`) may be a line of up to 96 KB; every other line keeps its limit. More bytes than announced, or a part before the start, closes the connection. Between the engine and KOS Start each transfer has a number of its own, so a late line never touches the next one; KOS Start gone, or another phone shown, ends both.
- **The engine never gets a path.** KosStart.exe opens the file and writes the picture, as the user; the engine, elevated, passes on parts it can't place. A picture goes to Pictures\KOS, and opens in the person's own viewer once it is whole (one that begins to come over 30 s after the click is only saved), under a cleaned name with a picture's own ending (`.jpg`, `.png`, `.heic` and the like: nothing Windows would run), always a new file, with the mark Windows gives a downloaded file (a FAT or exFAT disk can't keep it), and one that doesn't arrive whole is deleted (unless KosStart.exe itself is ended meanwhile).
- **Copied text** goes only on a click (*Paste there*; on the phone, the app's button) or through Android's *Share*, where the app shows the text and sends it on a tap (another app could open that screen by itself). Once KOS Start has put it on the clipboard the PC says so: in the panel, or in the engine's notice, held over a full-screen game.
- **A call** shows in the panel; with the panel closed, the engine's own notice says who is calling, held back over a full-screen game like the others (KOS Start's Do Not Disturb doesn't: the phone has its own) and gone when the ringing stops. The name goes to no log.

**From the engine to KOS Start.** KosStart.exe draws, as the user; the engine is elevated. Between them: a named pipe with a random name (128 bits), made first-instance-only, that only the signed-in user, SYSTEM and Administrators may open. The engine hands the name to KosStart.exe's window; the engine then checks that the program that opened it is the `KosStart.exe` beside it, and KosStart.exe that the pipe's other end is the `KosEngine.exe` beside itself (and lends it only its identity, not its rights). Not a file, as the game library's cache is: a file outlives the phone and can be read by more than those two. Known limit: a program of the same user that takes over KosStart.exe's own process reads what it shows, as it could read the screen. What KOS Start may ask is a closed list too (`ring`, `dnd`, `dismiss`, `clear`, `reply`, `media`, `file`, `file-data`, `photo`, `stop`, `clip`, `call`, `open`: the panel is on screen, and `copied`: the phone's text is on the clipboard), checked again by the engine, at most 20 at once and 5 a second (a file and its parts go at the phone's own pace, one file at a time; `stop`, `open` and `copied` are never dropped). Off, there is no pipe and no thread on either side.

## Web page for iPhones

**Beta, off by default.** The card's switch is labeled *Beta* with a line saying it was tested only in a browser on a PC, not yet on an iPhone (the user's decision, 2026-12-16: published as Beta before the iPhone checks). Off, KOS Engine opens no port for it and no firewall rule is made (`PhoneWebGateTests`). It stays Beta until the checks marked *blocking* below pass on a real iPhone.

An iPhone controls the PC through a page KOS Engine serves on the local network: the same screens as the app (PC, gamemode, profile, Stream Deck, games, sound, power, screenshot, save clip, devices), in English and Portuguese (Brazil), and it can be added to the Home Screen. No terminal (refused by the engine for a web device whatever the toolbox allowed) and no Wake PC (a browser can't send the packet; with the PC off the page isn't there). Made for the iPhone: an Android phone's browser can open the page too, but the card's steps are the iPhone's (Android has the app); only its removal texts also say where Android keeps the certificate.

**Its own switch** in KOS Toolbox, Settings › Phone › *iPhone (web page)*, apart from the app's, off by default, as administrator, with the same refusals as the app's (KOS Engine not installed, no local network, only Public networks). Turning it on:

1. makes a **certificate authority of this PC's own**: an ECDSA P-256 key in CNG, not exportable and never written (no PFX, no key container: `Making_the_certificates_writes_no_key_file`), a CA with path length 0, key usage *certificate signing* and *CRL signing* only, the same validity as the page's certificate, and **critical name constraints**: it may only sign this PC's IPv4 addresses (each /32, the addresses of the app's QR code), the DNS name and the e-mail `invalid` (RFC 5280 §4.2.1.10: a constraint covers only the name form it names, so without these the authority could still sign any site's or mailbox's name), and no IPv6 address at all;
2. signs with it the **page's certificate** (P-256, those addresses as IP SANs, *server authentication*, 825 days: Apple's limit for a server certificate, also under a root the user installed) and the authority's key is gone. `%ProgramData%\TheKOS\Phone\web-cert.pfx` (with its key) and `web-ca.cer` are readable by SYSTEM and Administrators only;
3. saves `WebEnabled` and adds the KOS Firewall rule `KOS Phone web page` (and Windows Firewall's of the same name) for **TCP 47914**, built like the app's;
4. wakes KOS Engine, which opens the port.

**Turning it off** removes both rules (fails closed like the app's) and **deletes the page's certificate and its key** (KOS Engine's TLS needs the key in Windows' machine key store while the page is on, as the app's port does; Windows deletes that copy when the engine closes the page, but an engine that crashes or is killed meanwhile leaves that key file under `%ProgramData%\Microsoft\Crypto\Keys`): turned on again, a new authority is made and every iPhone installs the new profile. Uninstalling deletes the `Phone` folder and both Windows Firewall rules. When this PC's addresses change, the card says so and offers *New certificate* (every iPhone again); a reserved address in the router avoids it.

### Pairing an iPhone

*Pair iPhone* on the card:

1. **The profile.** The card writes a random file name and a deadline in `phone.json`; KOS Engine then serves the profile on **TCP 47915**, plain HTTP, for at most **5 minutes** and **only until its first complete download**, with the rule `KOS Phone profile` for that time only. It answers one `GET` of that name with a Host that is one of this PC's addresses and the port (DNS rebinding refused); one connection at a time, each with 5 s in all for its request however slowly the bytes come; nothing is counted against an address (any page open on the iPhone could send what would count and shut it out); the name is never logged. Before showing the QR code, the card checks that the program listening on that port is the installed `KosEngine.exe` (`GetExtendedTcpTable`), so a program of the user that took the port first serves nothing the QR code points at. The card shows the address of each download. The profile holds **exactly one payload**, the authority's certificate (`com.apple.security.root`): no Home Screen icon, VPN, DNS or Wi-Fi.
2. **The read-back.** On the iPhone, before tapping *Install*, the user opens the downloaded profile, checks it lists one certificate, opens its details, and types in the card **the first 20 hex characters (80 bits) of its SHA-256** and **how many certificates the profile lists**. The card never shows the fingerprint itself. Only when both match (1 certificate) does it make a pairing code; otherwise it says the profile may have been swapped on the way, to delete it from the iPhone and not turn its trust on. 80 bits because the same profile serves every iPhone for up to 825 days: whoever saw the real one pass has that long to search for a look-alike, and 32 or 64 bits could be matched; the count because a swapped profile could carry the real certificate plus a second authority.
3. **Trust and pair.** Install, then turn on full trust in Settings › General › About › Certificate Trust Settings (exactly one new entry), open the page from the card's second QR code (`https://<address>:47914/`), *Add to Home Screen*, open it from the Home Screen and **type the code there** (10 characters of Crockford's base32, 50 bits, shown `ABCDE-FGHJK`; spaces, dashes, case, O/0 and I/L/1 don't matter; five minutes, once, dropped after five wrong answers).

What this protects against, and what not:

- Someone who later steals the page's key (or the PC) can stand in, for that iPhone, for **those IP addresses only, on any port, for any app, on any network** until the certificate expires (more than the app allows: there the certificate is pinned inside the app). Never for a named site, never for e-mail, never as another authority (if iOS honors the constraints: blocking check). Turning the page off deletes the key (but see *Turning it off* for a crashed engine).
- The first contact: an active attacker on the home network during those minutes could swap the profile; the read-back is the defence, and it holds only if the user checks before turning trust on and answers the count truthfully.
- If the PC is already compromised when pairing, nothing here helps.

### The connection

HTTPS and WebSocket over TLS 1.2/1.3 with the page's certificate, on TCP 47914, through the same server as the app (`PhoneServer`): the same messages (version 3), one JSON object per WebSocket text message, at most 1024 bytes from the phone, text only; the same time limits, sign-in deadline and attempt limits (counted per address across both ports), at most 8 web connections and 6 not signed in per address (a browser fetches the page's files on connections of their own). Only what the page's own WebSocket does (a wrong code or token, no sign-in in time) and a wrong Host count: a `POST`, another `Origin`, an aborted request or a dropped or idle handshake don't, since any site open on the iPhone (and Safari's own idle connections) could send them and lock the iPhone out. The cost: a device on the network can keep the page's free connections busy (the page only; codes and tokens are still counted).

- **Host**: every request must carry a Host that is one of the addresses the certificate names, with the port; anything else (another address, `localhost`, a name pointing at this PC: DNS rebinding) gets `421` and counts as a failure of the address (a browser that trusts the page never sends one: the certificate names no host). Only `GET`; a request head of at most 4 KB, every header once.
- **Origin**: `/ws` becomes a WebSocket only with the WebSocket headers and an `Origin` exactly `https://<that Host>`; another site's page, `null` or none gets `403` before anything reaches the engine.
- **The page's files** are embedded in KosEngine.exe and served with `Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self' wss://<host>; manifest-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'`, `nosniff`, `no-referrer`, no CORS header. The page has no inline script or style, asks nothing of any other origin (`PhoneWebPageTests`), shows text from the PC only as text, and keeps its token in `localStorage` (never in an address).
- **Tokens are of their own class**: a web device's token signs in only on the web page, an app's only on the app's port; each side's pairing code pairs only its own side. Revoking closes the connection as for the app. The toolbox's switches (power, screenshots, save clip) apply to web devices too, checked by the engine.

### Checks on a real iPhone

With a test authority made on the test machine for the purpose (never committed or published, the same restrictions as the real one), on a test iPhone, removing the profile at the end. Not done yet: **NOT VERIFIED**.

**Blocking** (until all pass, the switch stays *Beta*):

1. A certificate from the test authority for **another IP address** → Safari refuses.
2. For a **DNS name** → refused.
3. With an **IPv6** address in the SAN → refused.
4. With an **e-mail** address in the SAN → refused.
5. An **intermediate authority** under it (path length 0) → refused.
6. iOS shows **the authority's SHA-256 and the profile's contents before *Install*** (or at least before trust is turned on: record which), and the 20-character and count checks work.

**Must work** (or the page doesn't deliver, without a security risk):

7. IP SAN and P-256 accepted; the page opens with no warning; `wss://` connects.
8. Add to Home Screen › Open as Web App; the pairing typed inside it is kept there.
9. 825 days accepted, 826 refused.
10. Revoking in the toolbox closes the iPhone's connection; removing the profile brings the warning back.

Windows' own chain engine already refuses checks 1-5 under the same restrictions (`PhoneWebTests.Windows_too_refuses_what_the_authority_may_not_sign`, `Windows_refuses_an_authority_under_it`); that says nothing about iOS. The page was used end to end only in a desktop Chromium on loopback.

## Limits

- Only this PC (loopback) and addresses inside one of its local networks may connect; others are closed before TLS (checked by the engine whatever the firewall says). The firewall rules narrow that to the address ranges of the Private or Domain networks of the moment the API was turned on (or the last new QR code). **Limit:** the network's category is read only then. A Public network joined later that uses the same address range (many routers use `192.168.1.0/24`) is let in by the KOS Firewall rule and the engine; with KOS Firewall on, Windows Firewall's profiles are off, so its `profile=private,domain` doesn't help either. The pairing code, the tokens and the attempt limits still apply; turn the API off before joining a network you don't trust.
- What "local network" means: any private IPv4 network an adapter of this PC is on (10.x, 172.16–31.x, 192.168.x, 169.254.x), whatever its size, except adapters Windows reports as tunnels. A VPN or virtual adapter that Windows doesn't report as a tunnel (some VPN clients, Hyper-V switches) counts as local; on a VPN whose other users can reach yours, turn the API off. Any program or user on this PC can reach it through loopback; pairing still needs the code of the QR code.
- At most 4 connections (and 4 of the phone's panel), and at most 2 from one address that haven't signed in (every loopback address counts as one; a device with several addresses on the network counts as several); 5 s for the TLS handshake, 10 s for the first line, **15 s in all from the connection to signed in** (however slowly the bytes come), 45 s of silence after that; a line longer than 1024 bytes closes the connection (on a signed-in panel connection 16 KB, and 96 KB for a transfer's parts).
- An address that fails 5 times (wrong code or token, a refused request, a failed handshake, a silent connection or one not signed in within 15 s) within 5 minutes is refused for 5 minutes.
- The engine's status window shows the API's own CPU and memory (line *Phone API*).

## Network

The phone API (and, when its Beta switch is on, its web page) is the only place KOS Engine **listens**; it makes no request. Nothing goes outside the local network: see [network.md](network.md#kos-engines-phone-api-opt-in-local-network-only).

## Cost

Measured on the development PC (6 cores, NVIDIA card, KOS Firewall on), KOS Engine's Native AOT build, CPU over 60–120 s windows, the client on the same PC through its LAN address:

| State | Engine CPU | Private memory | Threads |
|---|---|---|---|
| Off (never turned on) | 0.35 % of one core (the engine's own loop) | 24 MB | 7 |
| On, no phone | 0.34 % of one core | 25 MB | 10 |
| On, one phone connected (readings once a second) | 1.1 % of one core (0.18 % of the PC) | 33–39 MB | 16–18 |
| On, after 30 more connections | 0.21 % of one core | 32.5 MB (flat: no leak) | 13 |
| Off again | 0.26 % of one core | 32 MB until the engine restarts (TLS and NVAPI libraries stay loaded) | 12 |

Again with the Stream Deck, gamemode options, peripherals and terminal in the build (two 60 s runs each): off 0.23–0.34 % of one core, 21 MB, 8 threads; on with no phone 0.23–0.31 %, 27 MB, 10–11 threads; one phone connected 0.63–0.65 %, 33–34 MB, 12 threads. The Stream Deck, options and terminal cost nothing until used; the peripherals are read only when the phone asks (about 2 s for three devices here; a write and its read-back 0.5–4 s, the device's own time).

Answers on the same PC: a gamemode or profile request is answered (`ok`) in about 0.2 ms and the new state is sent in about 1 ms. The engine then does gamemode's Windows changes in its own loop (a few seconds on this PC); a second request sent meanwhile waits for them.
