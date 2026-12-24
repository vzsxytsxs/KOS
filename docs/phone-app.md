# KOS phone app (Android)

`phone/`: a small native Android app (Kotlin, Jetpack Compose) for KOS Engine's phone API ([phone-api.md](phone-api.md)), in five tabs on a bottom bar. **PC**: the game with its FPS and frame time, gamemode (its profile and switch inside the same block), CPU, GPU, RAM and VRAM as bars, the temperatures and the GPU clock, the profile; it warns inside the app when the CPU or GPU runs hot (CPU 90 °C, GPU 85 °C) or the game in front stops responding. **Gamemode**: *Director* shows live what KOS Governor's Director page shows (the game, its cores and load against the point where it widens, the grid of cores: the game's, a thread's own with its load, the avoided ones dashed, the game's busiest threads and the last decisions); *Options* has the gamemode options the PC allows, grouped, with the names and explanations KOS Governor shows (the PC sends them; an "i" opens the explanation from the bottom). **Deck**: a Stream Deck, what runs now as cards (a tap closes it) and every button as an app grid with the program's icon, ringed in green while it runs; holding ends the program. **Devices**: one card per mouse, keyboard or dock KOS supports, for DPI steps, polling rate, onboard profile, lighting and brightness; a dock showing the mouse battery says so in amber, with a button that turns that off. Its **Terminal** is the PC's command prompt, as the logged-in user without administrator rights, once the terminal is turned on in the toolbox and this phone allowed there (when Windows is signed in with a standard account, an administrator account with UAC at "Always notify", or with UAC off, where the toolbox warns that the terminal is then administrator access to the PC: otherwise the PC refuses it); it asks for the PIN set in the toolbox each time, on a large keypad (the PIN is never saved on the phone), and shows how long until it closes (5 minutes after it opened or after the last line, as the PC counts); the output is kept only in memory.

**With a KOS Engine that speaks version 2** of the API (the PC's `hello` says so; a version 1 PC sees the app as before and is never sent a version 2 request):
- **Deck** gets three sub-tabs, *Deck*, *Games* and *Sound*. *Games* is the PC's game library as a grid of covers, newest played first, with a search box; a cover is asked for only while its tile is on screen, one at a time, and kept in memory while the app runs; the game's name shows while it has none. A tap starts the game on the PC (the phone sends only the library id). The game that turned gamemode on is ringed in green with its profile. *Sound* has the volume and mute of the default output and of each program playing sound, the output picker and the media keys (play/pause, next, previous); a slider sends once when let go.
- **Power** on the PC tab (Shut down, Restart, Sleep, Lock) appears only when *Power from the phone* is on in KOS Toolbox › Settings › Phone (off by default; the phone learns it when it connects); each needs a 1 s hold that fills in amber (TalkBack: the long-press action).
- **Wake PC**: the app keeps the MAC address the PC sent with the pairing; while the PC doesn't answer, the PC tab offers *Wake PC*. It needs Wake on Magic Packet on in the PC's network adapter and, to wake a PC that is shut down, the driver's own wake-from-shut-down switch where it has one (Realtek's *Shutdown Wake-On-Lan*, `S5WakeOnLan`; JMicron's `WakeFromS5`; Windows' own Intel driver has none). KOS Toolbox › Settings › Phone shows both per adapter, with *Turn on* where either is off (one write, one adapter restart). The firmware must allow it too: ErP/EuP off and wake by PCI-E or LAN on; KOS only says so and never changes the BIOS.
- **Screenshot** on the PC tab, shown only when *Screenshots* is on in KOS Toolbox (Settings › Phone; off by default): the PC saves it where its own screenshots go and sends a copy (JPEG); *Save to phone* puts it in Pictures/KOS (Android 10 and newer, no permission; the button is hidden on older Android).
- **Save clip** on the PC tab, shown only while the PC's instant replay records and *Save clip* is on in KOS Toolbox (Settings › Phone; off by default): the PC saves the replay's last seconds as an MP4 there (nothing is sent to the phone); one per clip length, 12 an hour from all phones.
- **Session summary**: when gamemode turns off while the app is open, a sheet shows the game, how long it ran, its average FPS and 1 % low and the average CPU and GPU temperatures (values the PC didn't measure are left out).

**With a KOS Engine that speaks version 3**, while couch mode's name search is open on the PC, a *Write on the PC* card shows on top of every tab: what is typed there goes to that field, and Done or Send confirms it. It goes away when the field closes.

**Design.** One action colour (green: on, active) and one warning colour (amber), three greys for surfaces, Roboto in Regular and Bold only, four text sizes (14, 16, 20, 40 sp), cards with 16 dp corners and no dividers; monospace only inside the terminal. They are all in `Theme.kt`, and `DesignRulesTest` fails on any colour, weight, size or font family set elsewhere. On a tablet the content keeps a phone's width, centred.

- **Local network only.** The app connects to the addresses in the toolbox's QR code and nowhere else: it takes only private IPv4 addresses (192.168/16, 10/8, 172.16/12, 169.254/16), never a name. The one other packet it sends is *Wake PC*'s: the 102-byte magic packet by UDP to port 9 of the broadcast address of the phone's network that holds the PC's address, and to 255.255.255.255 from that network's address, only when you tap it. No analytics, no telemetry, no push notifications, no Google services, no work in the background: the connection is open while the app is in front and closed when it isn't.
- **Pinned PC.** The TLS certificate's SHA-256 comes from the QR code; a connection to anything else fails.
- **Storage.** The PC's addresses and MAC address, the pinned fingerprint and the phone's token stay in the app's private storage; backups and device transfers are off for it. Covers and screenshots are kept only in memory, except a screenshot you save.
- **Permissions.** Network (the PC) and camera (the QR code, asked when you tap *Scan*). The link can also be pasted instead.
- **One connection.** Once signed in, the app sends a ping every 15 s, so the PC doesn't close a quiet connection (45 s limit); a dropped one is retried after 1, 2, 4, up to 10 s.
- **Language.** English, or Brazilian Portuguese chosen in the app's settings menu (*Language*), whatever the phone's language: kept in the app's own preferences (forgetting the PC keeps it) and applied at once, no reinstall. Texts are string resources (`values/strings.xml`, `values-pt-rBR/strings.xml`); `StringsXmlTest` fails on a text missing from either file or with different placeholders. Texts the PC sends (game names, notices) come in the PC's language.
- **Libraries.** Jetpack Compose (Material 3), CameraX and ZXing core (reading the QR code), all Apache-2.0. None of them talks to the network. *Licences* in the settings menu (the dots on the PC tab) shows them with the license text ([THIRD-PARTY.md](../THIRD-PARTY.md)).

## Use

1. On the PC: KOS Toolbox › Settings › Phone: turn on the switch at the top (*Phone API*). A QR code appears (valid five minutes, once).
2. On the phone (same Wi-Fi or network as the PC): open KOS, **Scan QR code**, point at the screen.
3. The PC tab opens. The settings menu (the dots at the top right of the PC tab) shows how long the app took to open and how long the last gamemode press took (answered by the PC, then confirmed by the new state).

*Forget this PC* (in the settings menu) deletes the pairing on the phone; revoke it in the toolbox too. If the toolbox revoked it or its token expired (30 days without use), the app asks to pair again.

## Build

Gradle 8.14.3 (not in the repository: no wrapper jar), JDK 17, Android SDK platform 35 and build-tools 35.0.0:

```
cd phone
gradle :app:testDebugUnitTest      # JVM tests against a fake KOS Engine (a real TLS server on loopback)
gradle :app:assembleRelease        # app/build/outputs/apk/release/app-release.apk
gradle :app:recordPaparazziDebug   # every screen as a PNG, 360 dp phone and tablet, in app/src/test/snapshots (not in git)
```

The screenshots come from Paparazzi (Android's layout renderer on the JVM: no emulator, no device); it is a test-only plugin, nothing of it goes into the APK, and its downloads are pinned in `gradle/verification-metadata.xml` like every other one. A plain test run draws every screen too, so a layout that throws fails the tests.

### Updating a dependency

Every download is pinned by SHA-256 in `gradle/verification-metadata.xml`, so a version bump (by hand or from a Dependabot pull request) fails the build until the new hashes are there. Dependabot does not write that file. To add them:

1. With Gradle 8.14.3 (the version CI uses; another one can resolve other artifacts), run `gradle --write-verification-metadata sha256 :app:testDebugUnitTest :app:assembleRelease` on the branch with the bump. Gradle records whatever the repository serves at that moment (signatures are not checked), so:
2. Review the diff of `verification-metadata.xml`: only the bumped coordinates (and what they newly pull in) may be added or changed; anything else is a reason to stop.
3. Check at least the bumped artifact's hash against a second source, not the repository Gradle downloaded it from (for example the project's own release page or signed release, or a download through another mirror).
4. The Kotlin plugin markers (`org.jetbrains.kotlin.android` and `org.jetbrains.kotlin.plugin.compose`) are the one exception to "one hash": Maven Central and the Gradle Plugin Portal serve different POMs for them, and Gradle takes the Portal's when Central doesn't answer, so each has Central's hash plus the Portal's as `also-trust`. On a Kotlin bump, fetch both copies (`repo.maven.apache.org/maven2/...` and `plugins.gradle.org/m2/...`), check that each declares only the matching Kotlin plugin of the same version, and pin both.

Ceilings found in 2026-12 by building (compileSdk 35): Paparazzi 1.3.5 renders with an older layoutlib, so a Compose newer than BOM 2025.03.01 (it calls an Android 15 text API) fails the screenshot tests, and the only Paparazzi for newer SDKs is a 2.0 alpha that needs JDK 21. CameraX 1.6+ needs compileSdk 36; Compose BOM 2026.08+ and CameraX 1.7 need 37 (Android Gradle plugin 9). The R8 in Android Gradle plugin 8.13 reads Kotlin metadata up to 2.2, so the Kotlin compiler stays at 2.2.x until the plugin moves (2.3+ builds, with R8 warnings on the release APK).

The release build is minified (R8) and signed with the build machine's **debug key**: a test build to install on your own phone, not one to publish. CI builds the same APK on Linux and keeps it as the `kos-phone-apk` artifact. Android 8.0 (API 26) or newer.
