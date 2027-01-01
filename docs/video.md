# KOS Video

A video player (`shell/video`, C++) that cuts a video, removes its sound, and removes its metadata. `KosVideo.exe` is one file with no
.NET and no third-party code: Windows' own Media Foundation decodes (on the GPU when it can), encodes and writes, Direct2D draws the
bars. What it decides without a window (reading an MP4's boxes, where a cut falls, what the metadata cleaner removes, the cut itself,
the registration) also builds as `KosVideoCore.dll`, which the xUnit tests load. The code it shares with KOS Photos is in `shell/media`
(saving, the notice inside the window, the theme's colors, the option to open without administrator rights). It links no network
library and asks for no elevation.

It is installed by default (a part of KOS Setup of its own, `video`) and listed in **Open with** and in Settings › Apps › Default apps. A file it opens keeps Windows' own look in Explorer: its
thumbnail where Windows makes one, else Windows' video file icon (not KOS's logo).
**It never makes itself the default app** on an existing Windows: what opens a video on a double click stays what it was. A new KOS image opens its video types with KOS Video (the image's default app associations, `data\image\default-app-associations.xml`; no `UserChoice` is written).

## Playing

A file given by Explorer (a double click when it is the default, "Open with"), dropped on the window, or chosen with Ctrl+O. Files
only: something written as an address (`http://...`) is refused before anything reads it. A file on a network share opens like any
other file, through Windows' own file access. A file that doesn't play says why in the window (not there anymore, access denied, a
format Windows has no reader for, a video Windows has no decoder for, a Windows without its media features).

| Key | What it does |
| --- | --- |
| Space, a click on the video | Play, pause |
| Left, Right | 5 seconds back, forward |
| `,` and `.` | One frame back, forward |
| Home, End | The start, the end |
| Up, Down, mouse wheel | Volume |
| M | Sound off, on |
| F11, a double click on the video, Esc | Full screen, and out of it |
| Page Up, Page Down | The previous and the next video of the folder, by name |
| Ctrl+E | The cut's bar; I and O mark where the part starts and ends, Ctrl+S saves a copy |
| V | Subtitles off, on |
| G, H | Subtitles 0.1 s earlier, later |
| Ctrl+I | The info panel: the file, its tracks, the metadata found, "Remove all metadata" |
| Ctrl+O | Open |

One frame back is exact in the MP4 family, where the app reads each frame's time from the file; in other formats it is Windows' own
step back, 1/24 of a second. Over 60 frames a second a step back is 16 ms (two frames at 120).

The language is KOS's (`HKCU\Software\TheKOS`, `Language`), English or Portuguese (Brazil); every text is in `shell/video/Text.h`.

## Subtitles

A `.srt` or `.vtt` file beside the video with the same name is shown by itself, with or without a language in the name (`film.srt`,
`film.pt-BR.srt`, `film.en.forced.srt`). With several, Windows' language comes first, then the one without a language. Dropping a
subtitle file on the window, or choosing it with Ctrl+O, adds it to the video on screen. Nothing is downloaded.

White with a dark outline, at the bottom of the picture and centred, above the controls while they lie over the video and above the notice while one shows. The button
(it shows only when there is a subtitle) has Off, each file by its language or name, **Open file...** and the text size (small,
medium, large). The player remembers the size and whether subtitles are used (`HKCU\Software\TheKOS\Media`,
`VideoSubtitleSize` 0-2 and `VideoSubtitles` 0/1). The delay counts for the video on screen only and isn't saved.

- UTF-8 (with or without BOM), UTF-16, and otherwise Windows' code page, so accents in old files come out right.
- Italic, bold and line breaks work; other marks (`<font>`, `<u>`, VTT classes and voices, `{\an8}`) are removed, so every line
  shows at the bottom. Lines that overlap show together (up to 6).
- A subtitle file is untrusted: 8 MB, 30 000 cues and 1 000 characters a cue at most; a broken cue is skipped, the rest is shown.

### Tracks inside the video

Read by KOS Video itself (Media Foundation hands none of them to the player), and listed after the files beside it:

| Inside | Shown |
| --- | --- |
| MP4, MOV: `tx3g`, QuickTime `text` | yes, with bold and italic |
| MKV, WebM: SRT, WebVTT | yes |
| MKV: ASS, SSA | as plain text: no styles, positions or effects; drawings are left out |
| PGS, VobSub, DVB (pictures) | listed, gray |
| other formats, compressed or header-stripped tracks | listed, gray |

An MKV's lines are spread through the whole file: they are read in the background while the video plays, and on a large file or a
slow disk or share the last ones arrive after a while. Cutting keeps none of them and says so.

## Formats

| Format | Plays | Cut, remove the sound | Remove metadata |
| --- | --- | --- | --- |
| MP4 family (`.mp4 .m4v .mov .3gp .3g2`) | yes (H.264; HEVC and AV1 when Windows has the decoder) | yes: the result is an `.mp4` | yes, without re-encoding |
| MKV, WebM | yes, what Windows decodes | no | no |
| AVI, WMV | yes | no | no |
| MPEG (`.ts .m2ts .mts .mpg .mpeg`) | yes | no | no |
| FLV | no: Windows has no reader for it | no | no |

A fragmented MP4 (a recording that was never finished, a streaming download), a protected one, and a file over the limits below play
but can't be edited. Where a button can't work it is off, and its tip says why.

## Cutting, and removing the sound

Ctrl+E opens the cut's bar. Mark where the part starts (I) and ends (O), then choose **Keep** (the result is that part) or **Remove**
(the result is the video without it, joined). **Remove the sound** works with or without a cut.

- **Fast** (the default) encodes nothing again: the video and sound samples are copied, so no quality is lost and it takes seconds.
  A video can only start on a key frame, so the cut starts on the key frame nearest to the mark; **the bar shows where it really
  falls** before anything is written.
- **Exact** falls on the frames marked. The video is decoded and encoded again with the GPU's encoder (H.264; HEVC stays HEVC when this PC has an
  HEVC encoder; 8 bits a channel, so an HDR video loses that), with a progress line and a Cancel button. A canceled
  cut leaves no file.
- **Save a copy** (Ctrl+S, the main button) writes `name (cut).mp4` or `name (no sound).mp4` beside the original; never over a file
  that exists (`name (cut 2).mp4`, ...).
- **Replace the original** writes a temporary file in the same folder, checks it, and only then renames it over the original.
  Whatever fails, the original is whole. It is off when the original isn't an `.mp4` or `.m4v` (the result is always an MP4).
  The file in the original's place is a new one: it takes the folder's permissions (ones set on the original file alone are not
  carried over), and a hard link to the original keeps the old content.
- A save follows no junction in the folder's path once it has begun (with UAC off the app runs as an administrator, and the folder may be one another
  account can change). The original's folder is opened once and held: it can't be deleted or renamed, nor can a folder above it.
  The save works where that folder really is, keeps a hidden file of its own in it (`name.kos-....tmp.guard`, gone when the save
  ends) so it can't be made a junction, renames the new file by its handle relative to the folder's, and deletes by handle. A
  folder where another volume is mounted is never on the way. Shared with KOS Photos (`shell\media\Save.cpp`).
  Not covered yet: the original itself is read again by its name (a link put at that name is followed), and the folder is the one
  its path leads to when the save begins, not checked against the one the video was opened from.
- After writing, the app opens the result again and checks it: the number of frames, the length and the sound tracks the plan
  promised, starting on a key frame. A file that fails the check is deleted and the notice says so.
- A cut doesn't keep a subtitle track; the notice says so when the original had one.
- Nothing asks "are you sure?": the result (the name written, or why it failed) is the notice in the window.

What Windows' writer stamps on the new file (its dates, its version, an encoder name) is removed right after writing, with the same
cleaner as below.

## Remove all metadata

The info panel (Ctrl+I) lists what the file holds: title, author, comment, location, camera make and model, software, dates, cover
picture, chapters, XMP, track and handler names, the encoder's name, data tracks (the GPS track of a phone or an action camera), and
bytes left in unused space. **Remove all metadata** writes `name (no metadata).ext`; **Replace the original** is the same checked
replace as above.

- **Nothing is encoded again and nothing moves**: the copy has the original's size, and the video and sound bytes are the same,
  where they were. Each piece of metadata becomes unused space filled with zeros; a GPS or chapter track is taken out of the movie
  and its bytes zeroed.
- The copy is a new file, so it has no alternate data streams (a download's `Zone.Identifier` goes too). Because the download mark
  goes, a file whose name doesn't end like a video's (a video's bytes under a program's name) is not cleaned at all: the buttons are
  off and say why.
- **The copy is read again before it is kept.** Anything left that could be removed is an error: the copy is deleted and the notice
  says so. The app never says "removed" for something it didn't remove.
- **What stays, and is said so in the list**: text an encoder wrote inside the compressed video itself (for example the encoder's
  name and settings). It shows as "found, not removable without re-encoding", before and after.
- A file whose video or sound is stored where the cleaner would write (inside unused space or a metadata box) is refused whole:
  nothing is removed and the reason is shown.

## Files from anywhere

A video is untrusted input. The app's own MP4 reader checks every size and offset against the bytes that are really there before
reading, never trusts a table for its own length, and has limits: 12 boxes deep, 100 000 boxes, a 256 MB movie box, 64 tracks,
4 million frames in a track and 8 million in all of them, 32 references in a track. Past a limit the file still plays; it just
can't be edited. The tests feed it truncated, lying and
looping files, and run under AddressSanitizer. Decoding itself is Windows' (Media Foundation), given an open file and never an
address. What the app is given must be a file: not an address (`://`), not a device (`\\.\...`), and not a file's alternate data
stream (`a.mp4:name`); anything else is refused before it is read. Nothing written inside a file makes Windows' readers go to the
network either: a test with a listener on 127.0.0.1 opens, the way the app does (the player and the cut's reader, each given the open
file), an MP4 whose data reference is an `http://` address, HLS playlists (also under an `.mp4` name) and a DASH manifest. Windows
refuses each as a type it can't read (`0xC00D36C4`) and nothing connects; the same reader handed an address the other way (never
the app's) does connect, and the same MP4 grown with a `free` box in place of the address plays. Not checked: a reference to a
network share (`\\server\...`), which that listener can't see.

**Administrator rights.** KOS Video asks for none. But with UAC off (KOS's Advanced profile) every program the user starts has a full
administrator token, KOS Video too, so a flaw in a decoder reached by a hostile video would run as an administrator. The option
**Open without administrator rights** (the info panel; off by default) changes that: the app starts itself again under a standard
user's token and that process opens the file. It adds security when opening files from the internet, in exchange for a slower open,
and it is not a sandbox (with UAC off it limits what a flaw can do at that moment, but the app still reads and writes the user's
own files and settings). Measured: about 10 ms more to the first frame (see "Measured" below). The setting is `HKCU\Software\TheKOS\Media`, `OpenWithoutAdmin` = 1, one value for KOS Photos and KOS Video
(`shell/media/Token.h`).

## What it writes on the PC

`KosVideo.exe --register` (run by KOS Setup and by the KOS image's first boot, as an administrator, from `Program Files\KOS\video`) writes
only things with its own name, under `HKLM\SOFTWARE`:

- `Classes\KOS.Video.File` (how to open a video with it) and `Classes\Applications\KosVideo.exe`;
- one value, `KOS.Video.File`, in `Classes\<.ext>\OpenWithProgids` of each type in the table above (not `.flv`);
- `KOS\Video\Capabilities` and its line in `RegisteredApplications` (Settings › Default apps);
- `KOS Video.lnk` in all users' Start menu.

It never writes a type's default value or `UserChoice`. `--unregister` (KOS Setup, when the part is unticked or KOS is uninstalled)
removes exactly those and nothing of another app (a type's `OpenWithProgids` key that it had to create stays, empty). Spaces around
the option don't count (a script's `KosVideo.exe --register >nul` reaches the app as `--register ` with a space), and any other
option that starts with `--` is an error: it is never taken for a file to open. The app keeps no settings file: besides the one option
above it remembers the volume and mute the user left when it closed, for every video (`HKEY_CURRENT_USER\Software\TheKOS\Media`,
DWORD `VideoVolume` 0-100 and DWORD `VideoMuted` 0 or 1; a value that is missing, of another type or out of range reads as full volume,
not muted). With several windows open, the one closed last is the one remembered.

## Measured

On one PC (6 processors, GeForce GTX 1650 SUPER, Windows 11 build 26200, UAC off), 2026-12-15, the release build started from its build
folder, ten runs each, median. The screen was in a 1024 x 768 mode at 60 Hz for these runs.

| What | Result |
| --- | --- |
| A 41 s KOS replay clip (H.264, 1024 x 768, 60 frames a second, 28 MB), from starting the program to its window | 326 ms warm, 652 ms with a cold disk cache |
| ... to the first frame of the video in the window | 591 ms warm, 977 ms cold |
| ... with "Open without administrator rights" on (two processes) | 336 ms to the window, 601 ms to the first frame, warm |
| Playing 1920 x 1080 at 60 frames a second (H.264), 30 s | 3.8 % of one processor (0.6 % of the machine), 111 MB of memory |
| ... its decoding | on the GPU: Windows counts 21 % of the card's video decode engine for the process, and no CPU decoder's load |
| Playing the replay clip | 1.5 % of one processor, 2 % of the video decode engine |

The option's cost, 10 ms, is inside the spread of the runs (a standard deviation near 75 ms). The time of drawing each frame is not
in these numbers: with the screen in that mode Windows counted no work on the card's 3D engine for any program.

## What it does not do

It plays what Windows plays, and no more:

- **FLV** doesn't open: Windows has no reader for it.
- **AC-3 and DTS sound** is silent where Windows has no decoder for it; the window says which sound it couldn't play.
- **HEVC and AV1 video** play only where Windows has the decoder (its video extensions); where it doesn't, the window says so.
- **Picture subtitles** (PGS, VobSub) aren't shown, and ASS/SSA effects aren't drawn.
- **Cutting, removing the sound and removing metadata** work on the MP4 family only. Any other format plays with those buttons off,
  and each button's tip says why.
- No playlists, no playback speed, no conversion between formats, no joining of different files.
