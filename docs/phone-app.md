# KOS phone app (Android)

`phone/`: a small native Android app (Kotlin, Jetpack Compose) for KOS Engine's phone API ([phone-api.md](phone-api.md)), in five tabs on a bottom bar. **PC**: the game with its FPS and frame time, gamemode (its profile and switch inside the same block), CPU, GPU, RAM and VRAM as bars, the temperatures and the GPU clock, the profile; it warns inside the app when the CPU or GPU runs hot (CPU 90 °C, GPU 85 °C) or the game in front stops responding. **Gamemode**: *Director* shows live what KOS Governor's Director page shows (the game, its cores and load against the point where it widens, the grid of cores: the game's, a thread's own with its load, the avoided ones dashed, the game's busiest threads and the last decisions); *Options* has the gamemode options the PC allows, grouped, with the names and explanations KOS Governor shows (the PC sends them; an "i" opens the explanation from the bottom). **Deck**: a Stream Deck, what runs now as cards (a tap closes it) and every button as an app grid with the program's icon, ringed in green while it runs; holding ends the program. **Devices**: one card per mouse, keyboard or dock KOS supports, for DPI steps, polling rate, onboard profile, lighting and brightness; a dock showing the mouse battery says so in amber, with a button that turns that off. Its **Terminal** is the PC's command prompt, as the logged-in user without administrator rights, once the terminal is turned on in the toolbox and this phone allowed there (only when Windows is signed in with a standard account, or an administrator account with UAC at "Always notify": otherwise the PC refuses it); it asks for the PIN set in the toolbox each time, on a large keypad (the PIN is never saved on the phone), and shows how long until it closes (5 minutes after it opened or after the last line, as the PC counts); the output is kept only in memory.

**Design.** One action colour (green: on, active) and one warning colour (amber), three greys for surfaces, Roboto in Regular and Bold only, four text sizes (14, 16, 20, 40 sp), cards with 16 dp corners and no dividers; monospace only inside the terminal. They are all in `Theme.kt`, and `DesignRulesTest` fails on any colour, weight, size or font family set elsewhere. On a tablet the content keeps a phone's width, centred.

- **Local network only.** The app connects to the addresses in the toolbox's QR code and nowhere else: it takes only private IPv4 addresses (192.168/16, 10/8, 172.16/12, 169.254/16), never a name. No analytics, no telemetry, no push notifications, no Google services, no work in the background: the connection is open while the app is in front and closed when it isn't.
- **Pinned PC.** The TLS certificate's SHA-256 comes from the QR code; a connection to anything else fails.
- **Storage.** The PC's addresses, the pinned fingerprint and the phone's token stay in the app's private storage; backups and device transfers are off for it.
- **Permissions.** Network (the PC) and camera (the QR code, asked when you tap *Scan*). The link can also be pasted instead.
- **One connection.** Once signed in, the app sends a ping every 15 s, so the PC doesn't close a quiet connection (45 s limit); a dropped one is retried after 1, 2, 4, up to 10 s.
- **Libraries.** Jetpack Compose (Material 3), CameraX and ZXing core (reading the QR code), all Apache-2.0. None of them talks to the network. *Licences* in the settings menu (the dots on the PC tab) shows them with the license text ([THIRD-PARTY.md](../THIRD-PARTY.md)).

## Use

1. On the PC: KOS Toolbox › System › Phone › **Turn on**. A QR code appears (valid five minutes, once).
2. On the phone (same Wi-Fi or network as the PC): open KOS, **Scan QR code**, point at the screen.
3. The PC tab opens. The settings menu (the dots at the top right of the PC tab) shows how long the app took to open and how long the last gamemode press took (answered by the PC, then confirmed by the new state).

*Forget this PC* (in the settings menu) deletes the pairing on the phone; revoke it in the toolbox too. If the toolbox revoked it or its token expired (30 days without use), the app asks to pair again.

## Build

Gradle 8.11.1 (not in the repository: no wrapper jar), JDK 17, Android SDK platform 35 and build-tools 35.0.0:

```
cd phone
gradle :app:testDebugUnitTest      # JVM tests against a fake KOS Engine (a real TLS server on loopback)
gradle :app:assembleRelease        # app/build/outputs/apk/release/app-release.apk
gradle :app:recordPaparazziDebug   # every screen as a PNG, 360 dp phone and tablet, in app/src/test/snapshots (not in git)
```

The screenshots come from Paparazzi (Android's layout renderer on the JVM: no emulator, no device); it is a test-only plugin, nothing of it goes into the APK, and its downloads are pinned in `gradle/verification-metadata.xml` like every other one. A plain test run draws every screen too, so a layout that throws fails the tests.

The release build is minified (R8) and signed with the build machine's **debug key**: a test build to install on your own phone, not one to publish. CI builds the same APK on Linux and keeps it as the `kos-phone-apk` artifact. Android 8.0 (API 26) or newer.
