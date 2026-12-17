# KOS Photos

A photo viewer (`shell/photos`, C++): it opens a picture fast, draws on it, and removes its metadata. `KosPhotos.exe` is one file with
no .NET: Windows' own codecs (WIC) decode and encode, Direct2D draws. What it decides without a window (the metadata walkers, the
drawing, the codecs, the view, the registration) also builds as `KosPhotosCore.dll`, which the xUnit tests load. The code it shares with
KOS Video is in `shell/media` (saving, the notice inside the window, the theme's colors, the option to open without administrator
rights). It makes no network call and links no network library.

It is installed by default (a part of KOS Setup of its own, `photos`) and listed in **Open with** and in Settings › Apps › Default apps. A file it opens keeps Windows' own look in Explorer: its
thumbnail where Windows makes one, else Windows' picture file icon (not KOS's logo).
**It never makes itself the default app**: what opens a picture on a double click stays what it was.

## Opening

A file given by Explorer (a double click when it is the default, "Open with"), dropped on the window, or chosen with Ctrl+O. A file
that doesn't open says why (not there anymore, access denied, empty, over 1 GB, no decoder in this Windows, damaged, over 256 million
pixels, not enough memory). A big JPEG shows a smaller decode first and the whole picture when it is ready. An animated GIF plays.

| Key | What it does |
| --- | --- |
| Left, Right | The previous and the next picture of the folder, in the order of the Explorer window the file came from (by name when there is none) |
| Mouse wheel | Zoom at the pointer |
| 0, 1 | Fit to the window, real size |
| Drag | Move the picture |
| R | Rotate (a view of the file: nothing is written) |
| F11, Esc | Full screen, and out of it |
| Ctrl+C | Copy the picture |
| Del | Move the file to the Recycle Bin |
| I | The info panel: name, folder, dimensions, format, size, the metadata found, and the options |
| D | The drawing mode |
| Ctrl+O | Open |
| Tab, Shift+Tab | The next and the previous button (a frame shows which); Enter or Space presses it |

**Delete never asks and never deletes for good**: the file goes to the Recycle Bin and a notice says so. Where Windows would delete it
permanently (a drive with no Recycle Bin, a file too big for it) nothing is deleted and the notice says that.

The language is KOS's (`HKCU\Software\TheKOS`, `Language`), English or Portuguese (Brazil); every text is in `shell/photos/Text.h`.

**How fast it opens.** Measured on the development PC (2026-12-15, the `kos-perf` skill's `photo-open.ps1`), the median of 10 starts in
milliseconds, from starting the program to its window being on screen, and to the process going idle (the whole picture decoded and
drawn). Warm is a start right after another; cold is a start after Windows' file cache was emptied. Windows Photo Viewer opened the same
files on the same PC.

| File | Start | KOS Photos: window, idle | Windows Photo Viewer: window, idle |
| --- | --- | --- | --- |
| A phone's JPEG, 4000 x 3000, 3.7 MB | warm | 213, 538 | 466, 1607 |
| | cold | 489, 823 | 804, 2027 |
| A very large JPEG, 12000 x 8000, 30 MB | warm | 478, 1098 | 466, 1571 |
| | cold | 898, 1549 | 791, 2017 |

KOS Photos' window comes up with the picture already in it: it reads the file and decodes the first view before showing anything. That
is why, for the very large file, its window appears a little after Windows Photo Viewer's (12 ms warm, 107 ms cold, the time to read
30 MB from the disk), while the whole picture is ready about half a second sooner.

## Formats

| Format | Opens | Saves a drawing as | Removes metadata |
| --- | --- | --- | --- |
| JPEG (`.jpg .jpeg .jpe .jfif`) | yes | JPEG (quality 95) | yes, without re-encoding |
| PNG | yes | PNG | yes, without re-encoding |
| GIF | yes (animated ones play) | a PNG copy: a GIF has 256 colors | yes, without re-encoding |
| WebP | when Windows has the WebP codec | a PNG copy: Windows has no WebP encoder | yes, without re-encoding |
| BMP (`.bmp .dib`) | yes | BMP | holds none |
| TIFF (`.tif .tiff`) | yes | TIFF | no: its metadata and the picture's own tags are one directory |
| HEIF (`.heic .heif`), AVIF | when Windows has the codec | a PNG copy: Windows has no encoder the app can count on | no: the file's item boxes would have to be rewritten |
| ICO | when Windows' decoder takes the icon (it refuses one whose pictures are PNGs without transparency, and the app says the file is damaged): its first picture | a PNG copy | holds none |
| JPEG XR (`.jxr .wdp`) | yes | a PNG copy | no |

**On a KOS install** (checked on a clean one, Windows 11 26H2, 2026-12-15) Windows' WebP, HEIF, HEVC and AV1 packages are there: JPEG,
PNG, GIF, WebP, BMP, TIFF and AVIF files opened. Not tried there: a HEIC file (none at hand; it needs the HEIF and HEVC packages,
which are installed) and JPEG XR (it opened on the development PC; its decoder is part of Windows). Where a package was removed, the file doesn't open and the app says Windows has no decoder for it.

When the drawing is saved as a PNG copy, "Replace the original" is off (it would change the file's format) and its tip says so. RAW
files are out of scope.

## Drawing

D opens the drawing bar: pen (P), line (L), arrow (A), rectangle (R), marker (M), text (T: click, type, Enter), eraser (E), six colors
(C goes to the next) and undo (Ctrl+Z). The tools, their geometry and the colors are the print editor's (`ShotDrawing`), and a test
holds the two to the same pixels. A mark's thickness follows the photo's size, so it looks the same on a small picture and on a 50
megapixel one. **The eraser paints white** over whatever is under it, the photo included, and can be undone like any mark.

- **Save a copy** (Ctrl+S, the main button) writes `name (edited).ext` beside the original; never over a file that exists
  (`name (edited 2).ext`, ...).
- **Replace the original** writes a temporary file in the same folder, opens it again to check it, and only then renames it over the
  original. Whatever fails, the original is whole. The file in the original's place is a new one: it takes the folder's permissions
  (ones set on the original file alone are not carried over), and a hard link to the original keeps the old content.
- A save follows no junction in the folder's path once it has begun (with UAC off the app runs as an administrator, and the folder may be one another
  account can change). The original's folder is opened once and held: it can't be deleted or renamed, nor can a folder above it.
  The save works where that folder really is, keeps a hidden file of its own in it (`name.kos-....tmp.guard`, gone when the save
  ends) so it can't be made a junction, renames the new file by its handle relative to the folder's, and deletes by handle. A
  folder where another volume is mounted is never on the way. Shared with KOS Video (`shell\media\Save.cpp`).
- Nothing asks "are you sure?": the result (the name written, or why it failed) is the notice in the window.
- Leaving the mode, switching photos or closing with an unsaved drawing doesn't ask either; the notice says the drawing was discarded.
- The saved file has the original's color profile and **no other metadata** (no EXIF, GPS, XMP, thumbnail, comment).
- A file whose name doesn't end like a picture's (a picture's bytes under a program's name) is not saved in its own format: the
  copy would keep that name ending without the download mark. The notice says so.

## Remove all metadata

The info panel lists what the file holds (camera, date, GPS, software, author, embedded thumbnail, XMP, IPTC, comments, text chunks,
data after the picture's end) and has two buttons: **Save a copy without metadata** (`name (no metadata).ext`) and **Remove from this
file** (the same checked replace as above). For JPEG, PNG, GIF and WebP the file is taken apart and put together without those pieces:
**the picture's data is copied byte for byte, never encoded again**. For other formats the buttons are replaced by the reason.

What stays, so the picture looks the same:

| Stays | Why |
| --- | --- |
| The color profile (ICC) | Without it the colors change |
| The orientation, alone in a new EXIF block, and only when the picture is turned | Without it the picture lies on its side |
| What the format needs to decode (JPEG tables, PNG palette and transparency, GIF and WebP animation) | It is the picture |

Everything else goes, known or not: the walkers keep a list of what stays, not of what goes. The new file is a new file: it has no
alternate data streams (a download's `Zone.Identifier` goes too). After writing, the app reads the file again and the notice says what
it found: nothing left, or what was. Because the download mark goes, a file whose name doesn't end like a picture's (a picture's
bytes under a program's name) is not written at all, and the notice says so.

## Files from anywhere

A picture is untrusted input. The app's own parsers (JPEG segments, PNG chunks, GIF blocks, RIFF/WebP chunks, the EXIF directory)
check every size and offset against the file before reading, never trust a count, and give up on a file with more than 65536 pieces.
Limits are checked before anything is allocated: a file over 1 GB isn't read, a picture over 256 million pixels isn't decoded, and one
over 100 million can't be drawn on. The tests feed them truncated, lying and looping files. Decoding itself is Windows' (WIC).

**Administrator rights.** KOS Photos asks for none. But with UAC off (KOS's Advanced profile) every program the user starts has a full
administrator token, KOS Photos too, so a flaw in a codec reached by a hostile picture would run as an administrator. The option
**Open without administrator rights** (the info panel's Options; off by default) changes that: the app starts itself again under a
standard user's token (the administrator groups deny-only, no privileges, medium integrity) and that process opens the file; if that
start fails, the app drops its privileges and still opens the file. It costs a second process start each time the app opens: measured
as above, the window of the phone's JPEG came up in 226 ms instead of 213 (warm) and 521 instead of 489 (cold), the very large one in
489 instead of 478 (warm), with the same processor time. It is
not a sandbox, and with UAC off it is not a full boundary: it limits what a flaw can do at that moment, but the app still reads and
writes the user's own files and settings, so code that got in could leave something there for the next sign-in, or the next program
the user starts, to run with full rights. If the second start fails the app keeps its administrator groups (only the privileges go)
and the switch still shows the saved setting. The setting is `HKCU\Software\TheKOS\Media`, `OpenWithoutAdmin` = 1,
one value for KOS Photos and KOS Video (`shell/media/Token.h`).

## What it writes on the PC

`KosPhotos.exe --register` (run by KOS Setup, by the KOS image's first boot and by the `/publish` skill, as an administrator) writes
only things with its own name, under `HKLM\SOFTWARE`:

- `Classes\KOS.Photos.Image` (how to open a picture with it) and `Classes\Applications\KosPhotos.exe`;
- one value, `KOS.Photos.Image`, in `Classes\<.ext>\OpenWithProgids` of each type above;
- `KOS\Photos\Capabilities` and its line in `RegisteredApplications` (Settings › Default apps);
- `KOS Photos.lnk` in all users' Start menu.

It never writes a type's default value or `UserChoice`. `--unregister` (KOS Setup, when the part is unticked or KOS is uninstalled)
removes exactly those and nothing of another app. The app keeps no settings file; the one option above is its only saved setting.
