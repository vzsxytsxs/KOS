package org.thekos.phone

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.wrapContentHeight
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.unit.dp
import app.cash.paparazzi.DeviceConfig
import app.cash.paparazzi.Paparazzi
import com.android.resources.Density
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.junit.runners.Parameterized

/**
 * Every screen drawn on the JVM (Paparazzi, no emulator), with made-up data like the design sketch's, on a 360 dp wide phone and on a
 * tablet. `gradle :app:recordPaparazziDebug` writes them to src/test/snapshots/images (not in git); a plain test run only draws them,
 * which fails on a layout that throws.
 */
@RunWith(Parameterized::class)
class ScreenShots(private val device: String) {
    companion object {
        /** phone360_pt: the 360 dp phone in Portuguese (Brazil), where the texts are longest (the test data stays English). */
        @JvmStatic @Parameterized.Parameters(name = "{0}") fun devices() = listOf("phone360", "tablet", "phone360_pt")
    }

    @get:Rule val paparazzi = Paparazzi(
        deviceConfig = when (device) {
            "phone360" -> DeviceConfig.PIXEL_5.copy(density = Density.XXHIGH, screenHeight = 2340) // 1080 px / 3 = 360 dp
            "phone360_pt" -> DeviceConfig.PIXEL_5.copy(density = Density.XXHIGH, screenHeight = 2340, locale = "pt-rBR")
            else -> DeviceConfig.PIXEL_C
        },
        maxPercentDifference = 0.0,
    )

    private val state = PcState(
        cpu = 34, cpuTemp = 57, gpu = 68, gpuTemp = 46, ramUsedMb = 6042, ramTotalMb = 16303, fps = 292, frameTimeUs = 3424,
        vramUsedMb = 1331, vramTotalMb = 8192, gpuClockMhz = 1920, gamemode = true, profile = 0, profiles = listOf("Profile 1", "Profile 2"),
        game = "Portal 2", running = listOf("steam", "discord"),
        director = Director(
            active = true, game = "portal2.exe", cores = "0-5", load = 72, widenAt = 85, widenSeconds = 10, hotSeconds = 0,
            threads = listOf(
                DirectorThread(1, "RenderThread", 74, 3, "own core"), DirectorThread(2, "GameThread", 66, 4, "own core"),
                DirectorThread(3, "AudioMixer", 31, -1, "waits"), DirectorThread(4, "TaskGraphWorker 3", 28, -1, "pool"),
            ),
            moved = listOf("discord.exe"), history = listOf("11:02:10 RenderThread got CPU 3", "11:12:40 Narrowed back to CPU 0 to 2, 5", "11:13:05 GameThread got CPU 4"),
            grid = listOf(
                DirectorCore(0, "Avoided", 0, ""), DirectorCore(1, "Game", 0, ""), DirectorCore(2, "Game", 0, ""),
                DirectorCore(3, "Own", 74, "RenderThread"), DirectorCore(4, "Own", 66, "GameThread"), DirectorCore(5, "Game", 0, ""),
            ),
        ),
        options = Options.FALLBACK.associate { it.key to if (it.key == "heavyThreads") 2 else if (it.key in setOf("wifiLowLatency", "lowLatencyAudio")) 0 else 1 },
        held = listOf("cleanMemory"),
    )

    private val deck = listOf("steam" to "Steam", "discord" to "Discord", "spotify" to "Spotify", "obs" to "OBS", "medal" to "Medal",
        "toolbox" to "Toolbox", "valorant" to "Valorant", "cs2" to "CS2").map { (id, name) -> DeckItem(id, name, null) }

    private val devices = listOf(
        Peripheral("A1B2C3D4E5F6", "Viper Ultimate", "mouse", 800, 100, 20000, 50, 1000, listOf(500, 1000, 2000, 4000), null, null, "static", 0x3DDC84, 70,
            listOf("dpi", "polling", "lighting", "brightness"), dockBattery = false, asleep = false, battery = 72),
        Peripheral("0A1B2C3D4E5F", "Mouse Dock", "mouse", null, null, null, null, null, emptyList(), null, null, "static", 0xFFFF00, 100,
            listOf("brightness", "dockBattery"), dockBattery = true, asleep = false),
    )

    private fun shot(tab: Int?, title: String, right: String, scroll: Boolean = true, message: String? = null, content: @Composable androidx.compose.foundation.layout.ColumnScope.() -> Unit) =
        paparazzi.snapshot {
            KosTheme { Frame(tab, {}, title, { T(right, color = Kos.Muted) }, message, {}, scroll, content) }
        }

    @Test fun pc() = paparazzi.snapshot {
        KosTheme { Frame(0, {}, "SKZ", { LinkLabel(Link.Online) }, null, {}) { PcScreen(state, true, null, {}, {}) } }
    }

    @Test fun pc_off_and_hot() = shot(0, "SKZ", "Connected") { PcScreen(state.copy(gamemode = false, gpuTemp = 88, game = "", fps = -1, frameTimeUs = -1), true, null, {}, {}) }

    @Test fun gamemode_director() = shot(1, "Gamemode", "Profile 1") { GamemodeScreen(state, Options.FALLBACK, true, 0, {}, { _, _ -> }) }

    @Test fun gamemode_options() = shot(1, "Gamemode", "Profile 1") { GamemodeScreen(state, Options.FALLBACK, true, 1, {}, { _, _ -> }) }

    @Test fun gamemode_info_sheet() = paparazzi.snapshot {
        KosTheme {
            Box(Modifier.fillMaxSize()) {
                Frame(1, {}, "Gamemode", { T("Profile 1", color = Kos.Muted) }, null, {}) { GamemodeScreen(state, Options.FALLBACK, true, 1, {}, { _, _ -> }) }
                Box(Modifier.fillMaxSize().background(Kos.Bg.copy(alpha = 0.6f)))
                Box(Modifier.fillMaxWidth().align(Alignment.BottomCenter).clip(RoundedCornerShape(topStart = 28.dp, topEnd = 28.dp)).background(Kos.S1)) {
                    Column { InfoContent(Options.FALLBACK.first { it.key == "wifiLowLatency" }.name, Options.FALLBACK.first { it.key == "wifiLowLatency" }.help) }
                }
            }
        }
    }

    @Test fun deck() = shot(2, "Deck", "Hold to force close") { DeckScreen(deck, state.running, true) { _, _ -> } }

    @Test fun devices() = shot(3, "Devices", "2 connected") { DevicesScreen(devices, true, { _, _, _, _ -> }, {}) }

    /** A dock that didn't answer still says it shows the battery and offers to turn that off (the PC's option, not a write to the dock). */
    @Test fun devices_asleep_dock() = shot(3, "Devices", "0 connected") {
        DevicesScreen(listOf(devices[1].copy(asleep = true, settings = listOf("dockBattery"))), true, { _, _, _, _ -> }, {})
    }

    @Test fun terminal_pin() = shot(4, "Terminal", "Not elevated") { TerminalPin(true, {}, initialPin = "48") }

    @Test fun terminal_session() = shot(4, "Terminal", terminalLabel(StringsXml.en, true, 4 * 60_000L - 1), scroll = false) {
        TerminalSession("C:\\Users\\hos>ipconfig\n\nEthernet adapter Ethernet:\n   IPv4 Address. . . : 192.168.0.12\n   Default Gateway . : 192.168.0.1\n\nC:\\Users\\hos>",
            true, {}, {}, Modifier.weight(1f))
    }

    private val games = listOf(
        Game("steam:730", "Counter-Strike 2", "Steam", 1765000000, "Competitive"), Game("steam:620", "Portal 2", "Steam", 1764000000, ""),
        Game("riot:valorant.live", "VALORANT", "Riot", 1763000000, ""), Game("epic:fn", "Fortnite", "Epic", 0, ""),
        Game("gog:1207658924", "The Witcher 3: Wild Hunt", "GOG", 0, ""), Game("added:c:\\games\\old.exe", "Old Game", "Added", 0, ""),
    )

    @Test fun deck_v2() = shot(2, "Deck", "Hold to force close") {
        Seg(listOf("Deck", "Games", "Sound"), 0, perRow = 3) {}
        DeckScreen(deck, state.running, true) { _, _ -> }
    }

    /** A plain picture standing in for a JPEG from the PC (a cover, a screenshot). */
    private fun picture(w: Int, h: Int, color: androidx.compose.ui.graphics.Color) = androidx.compose.ui.graphics.ImageBitmap(w, h).also {
        androidx.compose.ui.graphics.Canvas(it).drawRect(0f, 0f, w.toFloat(), h.toFloat(), androidx.compose.ui.graphics.Paint().apply { this.color = color })
    }

    @Test fun games() = shot(2, "Deck", "6 games", scroll = false) {
        Seg(listOf("Deck", "Games", "Sound"), 1, perRow = 3) {}
        GamesScreen(games, mapOf("steam:620" to picture(240, 360, Kos.Go), "epic:fn" to null), "steam:730", "", true, {}, {}, {}, Modifier.weight(1f))
    }

    @Test fun pc_screenshot_taken() = shot(0, "SKZ", "Connected") {
        ShotCard(picture(1600, 900, Kos.S3), false, true, true, {}, {})
    }

    @Test fun sound() = shot(2, "Deck", "") {
        Seg(listOf("Deck", "Games", "Sound"), 2, perRow = 3) {}
        SoundScreen(Audio(42, false, listOf(AudioOutput("0123456789ab", "Speakers (Realtek)", true), AudioOutput("ABCDEF012345", "Headset", false)),
            listOf(AudioApp("aaaaaaaaaaaa", "Spotify", 80, false), AudioApp("bbbbbbbbbbbb", "Discord", 65, true))), true, { _, _ -> }, { _, _ -> }, {}, {})
    }

    @Test fun pc_power_and_screenshot() = shot(0, "SKZ", "Connected") {
        PcScreen(state, true, null, {}, {})
        PowerCard(true) {}
        ShotCard(null, true, true, true, {}, {})
    }

    /** KOS couch mode on the PC waits for text: the card sits on top of whatever tab is shown. */
    @Test fun pc_typing() = shot(0, "SKZ", "Connected") {
        TypeCard("Search games", true, {}, {})
        PcScreen(state, true, null, {}, {})
    }

    @Test fun pc_offline_wake() = shot(0, "SKZ", "Reconnecting…") {
        WakeCard("Wake-up packet sent. The PC wakes only if its network adapter allows it (KOS Toolbox, Settings › Phone).") {}
        PcScreen(PcState(), false, null, {}, {})
    }

    @Test fun pc_searching() = shot(0, "SKZ", "Looking for the PC…") {
        MissingCard(null, true) {}
        PcScreen(PcState(), false, null, {}, {})
    }

    @Test fun pc_not_found() = shot(0, "SKZ", "Reconnecting…") {
        MissingCard(Missing.NoAnswer, false) {}
        WakeCard(null) {}
        PcScreen(PcState(), false, null, {}, {})
    }

    @Test fun pc_no_wifi() = shot(3, "Devices", "") { MissingCard(Missing.NoWifi, false) {} }

    @Test fun session_summary() = paparazzi.snapshot {
        KosTheme {
            Box(Modifier.fillMaxSize()) {
                Frame(0, {}, "SKZ", { LinkLabel(Link.Online) }, null, {}) { PcScreen(state.copy(gamemode = false), true, null, {}, {}) }
                Box(Modifier.fillMaxSize().background(Kos.Bg.copy(alpha = 0.6f)))
                Box(Modifier.fillMaxWidth().align(Alignment.BottomCenter).clip(RoundedCornerShape(topStart = 28.dp, topEnd = 28.dp)).background(Kos.S1)) {
                    SessionContent(SessionSummary("Portal 2", 42, 143, -1, 78, 71, "42 min of Portal 2: 143 FPS on average, CPU up to 78 °C."))
                }
            }
        }
    }

    @Test fun panel_card() = shot(0, "SKZ", "Connected") { PanelCard(true, true, {}) {}; PcScreen(state, true, null, {}, {}) }

    @Test fun panel_card_copy() = shot(0, "SKZ", "Connected") { PanelCard(true, false, {}, {}) {}; PcScreen(state, true, null, {}, {}) }

    @Test fun panel_before() = shot(null, "Show on the PC", "") { PanelContent(false, false, PanelAccess(false, false, false), true, true, {}, {}, {}, {}, {}) }

    @Test fun panel_accesses() = shot(null, "Show on the PC", "") { PanelContent(true, false, PanelAccess(false, true, false), true, true, {}, {}, {}, {}, {}) }

    @Test fun panel_parts() = shot(null, "Show on the PC", "") {
        Column(Modifier.offset(y = (-560).dp).wrapContentHeight(Alignment.Top, unbounded = true)) {
            PanelContent(true, false, PanelAccess(true, true, false, photos = false), true, true, {}, {}, {}, {}, {}, items = setOf(PanelItem.FILES, PanelItem.PHOTOS, PanelItem.CALLS))
        }
    }

    @Test fun panel_all_given_pc_off() = shot(null, "Show on the PC", "") { PanelContent(true, true, PanelAccess(true, true, true), true, true, {}, {}, {}, {}, {}) }

    @Test fun pairing() =shot(null, "KOS", "Not connected", message = "That code was used or has expired: make a new QR code in the toolbox.") {
        PairContent(false, {}, {}, {}) {}
    }

    /** The home screen widget at its smallest size, with the last reading. */
    @Test fun widget() {
        val view = paparazzi.inflate<android.view.View>(R.layout.kos_widget)
        view.findViewById<android.widget.TextView>(R.id.pc).text = "GAMING-PC"
        val r = view.context.res()
        view.findViewById<android.widget.TextView>(R.id.state).text = r.s(R.string.quick_gamemode, r.s(R.string.quick_on_at, "14:32"))
        view.findViewById<android.widget.TextView>(R.id.gamemode).setTextColor(Kos.Go.toArgb())
        val dp = view.resources.displayMetrics.density
        paparazzi.snapshot(android.widget.FrameLayout(view.context).apply { addView(view, (250 * dp).toInt(), (180 * dp).toInt()) })
    }
}
