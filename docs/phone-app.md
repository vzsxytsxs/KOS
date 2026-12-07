# KOS phone app (Android)

`phone/`: a small native Android app (Kotlin, Jetpack Compose) for KOS Engine's phone API ([phone-api.md](phone-api.md)). While it is open it shows the PC's temperatures, FPS and CPU, GPU and memory load, turns gamemode on or off, switches the Governor profile, and warns inside the app when the CPU or GPU runs hot (CPU 90 °C, GPU 85 °C) or the game in front stops responding. Its **Gamemode** tab shows gamemode, the game and the profile live, what the thread director does (the game's cores and load, its busiest threads and their cores, what it moved) and switches for the gamemode options the PC allows. Its **Devices** tab sets the DPI, polling rate, onboard profile, lighting and brightness of the mice, keyboards and docks KOS supports. Its **Deck** tab is a Stream Deck: the buttons set up in the toolbox, lit while their program runs; tap opens or closes, hold ends. Its **Terminal** tab is the PC's command prompt, as the logged-in user without administrator rights, once the terminal is turned on in the toolbox and this phone allowed there (only when Windows is signed in with a standard account, or an administrator account with UAC at "Always notify": otherwise the PC refuses it); it asks for the PIN set in the toolbox each time (the PIN is never saved on the phone) and closes after 5 idle minutes; the output is kept only in memory.

- **Local network only.** The app connects to the addresses in the toolbox's QR code and nowhere else: it takes only private IPv4 addresses (192.168/16, 10/8, 172.16/12, 169.254/16), never a name. No analytics, no telemetry, no push notifications, no Google services, no work in the background: the connection is open while the app is in front and closed when it isn't.
- **Pinned PC.** The TLS certificate's SHA-256 comes from the QR code; a connection to anything else fails.
- **Storage.** The PC's addresses, the pinned fingerprint and the phone's token stay in the app's private storage; backups and device transfers are off for it.
- **Permissions.** Network (the PC) and camera (the QR code, asked when you tap *Scan*). The link can also be pasted instead.
- **One connection.** Once signed in, the app sends a ping every 15 s, so the PC doesn't close a quiet connection (45 s limit); a dropped one is retried after 1, 2, 4, up to 10 s.
- **Libraries.** Jetpack Compose (Material 3), CameraX and ZXing core (reading the QR code), all Apache-2.0. None of them talks to the network. *Licences* at the bottom of the app shows them with the license text ([THIRD-PARTY.md](../THIRD-PARTY.md)).

## Use

1. On the PC: KOS Toolbox › System › Phone › **Turn on**. A QR code appears (valid five minutes, once).
2. On the phone (same Wi-Fi or network as the PC): open KOS, **Scan QR code**, point at the screen.
3. The dashboard opens. The line at the bottom shows how long the app took to open and how long the last gamemode press took (answered by the PC, then confirmed by the new state).

*Forget this PC* deletes the pairing on the phone; revoke it in the toolbox too. If the toolbox revoked it or its token expired (30 days without use), the app asks to pair again.

## Build

Gradle 8.11.1 (not in the repository: no wrapper jar), JDK 17, Android SDK platform 35 and build-tools 35.0.0:

```
cd phone
gradle :app:testDebugUnitTest      # JVM tests against a fake KOS Engine (a real TLS server on loopback)
gradle :app:assembleRelease        # app/build/outputs/apk/release/app-release.apk
```

The release build is minified (R8) and signed with the build machine's **debug key**: a test build to install on your own phone, not one to publish. CI builds the same APK on Linux and keeps it as the `kos-phone-apk` artifact. Android 8.0 (API 26) or newer.
