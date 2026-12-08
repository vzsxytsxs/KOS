package org.thekos.phone

import android.Manifest
import android.content.pm.PackageManager
import android.os.Build
import android.os.Bundle
import android.os.Process
import android.os.SystemClock
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.runtime.withFrameNanos
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.core.content.ContextCompat
import kotlinx.coroutines.delay

/** Pair (scan or paste the toolbox's QR link), then five tabs: PC, Gamemode, Deck, Devices and Terminal. */
class MainActivity : ComponentActivity() {
    private lateinit var session: PcSession
    /** Process start to the first frame drawn, in milliseconds (shown in the settings menu). */
    private var openedMs by mutableStateOf<Long?>(null)

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        session = PcSession(applicationContext)
        setContent {
            LaunchedEffect(Unit) {
                withFrameNanos { }
                if (openedMs == null) {
                    openedMs = SystemClock.uptimeMillis() - Process.getStartUptimeMillis()
                    reportFullyDrawn()
                }
            }
            KosTheme { App(session, openedMs, this@MainActivity) }
        }
    }

    override fun onStart() {
        super.onStart()
        session.start() // the connection is made off the main thread: the first frame never waits for it
    }

    override fun onStop() {
        session.stop()
        super.onStop()
    }
}

val TABS = listOf("PC", "Gamemode", "Deck", "Devices", "Terminal")

@Composable
private fun App(session: PcSession, openedMs: Long?, activity: ComponentActivity) {
    if (session.saved == null) {
        Frame(null, {}, "KOS", { LinkLabel(session.link) }, session.message, session::dismissMessage) { PairScreen(session, activity) }
        return
    }
    var tab by rememberSaveable { mutableStateOf(0) }
    var gamemodeTab by rememberSaveable { mutableStateOf(0) }
    var deckTabSaved by rememberSaveable { mutableStateOf(0) }
    var settings by remember { mutableStateOf(false) }
    val s = session.state
    val online = session.link == Link.Online
    // a version 1 PC has only the Stream Deck: games and sound stay hidden (and are never asked for)
    val v2 = session.pcVersion >= 2
    val deckTab = if (v2) deckTabSaved else 0
    if (settings) SettingsSheet(session.pcName, footer(openedMs, session), { activity.assets.open("third-party.txt").bufferedReader().use { it.readText() } },
        onForget = { settings = false; session.forget() }, onClose = { settings = false })
    session.summary?.let { SessionSheet(it, session::dismissSummary) }
    // the terminal's time left, from when the PC last restarted its idle timer
    var now by remember { mutableLongStateOf(SystemClock.elapsedRealtime()) }
    LaunchedEffect(session.terminalOpen) { while (session.terminalOpen) { now = SystemClock.elapsedRealtime(); delay(1000) } }
    val title = if (tab == 0) session.pcName.ifEmpty { "PC" } else TABS[tab]
    val right: @Composable () -> Unit = when (tab) {
        0 -> { { Row(verticalAlignment = Alignment.CenterVertically) { LinkLabel(session.link); MoreButton { settings = true } } } }
        1 -> { { T(s.profiles.getOrNull(s.profile) ?: "", Modifier.padding(end = 8.dp), color = Kos.Muted, maxLines = 1) } }
        2 -> { { T(when (deckTab) { 0 -> "Hold to force close"; 1 -> session.games?.let { "${it.size} games" } ?: ""; else -> "" }, Modifier.padding(end = 8.dp), color = Kos.Muted) } }
        3 -> { { T(session.devices?.let { list -> "${list.count { !it.asleep }} connected" } ?: "", Modifier.padding(end = 8.dp), color = Kos.Muted) } }
        else -> { { T(terminalLabel(session.terminalOpen, TERMINAL_IDLE_MS - (now - session.terminalActiveAt)), Modifier.padding(end = 8.dp), color = Kos.Muted) } }
    }
    LaunchedEffect(tab, online) { if (tab == 3 && online && session.devices == null) session.refreshDevices() }
    // the library and the sound are read each time their tab is shown
    LaunchedEffect(tab, deckTab, online, v2) { if (tab == 2 && online && v2) when (deckTab) { 1 -> session.refreshGames(); 2 -> session.refreshAudio() } }
    val gamesShown = tab == 2 && deckTab == 1
    Frame(tab, { tab = it }, title, right, session.message, session::dismissMessage, scroll = !(tab == 4 && session.terminalOpen) && !gamesShown) {
        when (tab) {
            0 -> {
                val pc = session.saved
                if (pc != null && pc.mac.isNotEmpty() && (session.link == Link.Off || session.link == Link.Retrying)) WakeCard(session.woke, session::wake)
                PcScreen(s, online, session.pendingGamemode, session::gamemode, session::profile)
                if (online && session.power) PowerCard(online, session::powerAction)
                if (v2 && s.replay && session.clipAllowed) ClipCard(online, session::saveClip)
                if (v2 && session.shotAllowed) ShotCard(session.shot?.second, session.shotPending, online, Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q, session::takeShot, session::saveShot)
            }
            1 -> GamemodeScreen(s, session.optionTexts, online, gamemodeTab, { gamemodeTab = it }, session::option)
            2 -> {
                if (v2) Seg(listOf("Deck", "Games", "Sound"), deckTab, perRow = 3) { deckTabSaved = it }
                when (deckTab) {
                    0 -> DeckScreen(session.deck, s.running, online, session::press)
                    1 -> GamesScreen(session.games, session.covers, if (s.gamemode) s.gameId else "", s.gameProfile, online,
                        session::wantCover, session::cancelCover, session::play, Modifier.weight(1f))
                    else -> SoundScreen(session.audio, online, session::volume, session::mute, session::output, session::media)
                }
            }
            3 -> DevicesScreen(session.devices, online, session::device, session::refreshDevices)
            else -> if (session.terminalOpen) TerminalSession(session.terminal, online, session::termIn, session::termClose, Modifier.weight(1f))
                else TerminalPin(online, session::termOpen)
        }
    }
}

/**
 * Every screen: its title and what it says on the right, the last refusal from the PC (amber, a tap hides it), the content, and the bottom
 * bar with the five tabs ([tab] null: none, while pairing).
 */
@Composable
fun Frame(
    tab: Int?, onTab: (Int) -> Unit, title: String, right: @Composable () -> Unit, message: String?, onDismiss: () -> Unit,
    scroll: Boolean = true, content: @Composable ColumnScope.() -> Unit,
) = Column(Modifier.fillMaxSize().background(Kos.Bg).statusBarsPadding()) {
    // on a tablet the title and the content keep a phone-like width, centred
    Box(Modifier.fillMaxWidth(), contentAlignment = Alignment.TopCenter) { Box(Modifier.widthIn(max = 720.dp)) { TopBar(title, right) } }
    Box(Modifier.fillMaxWidth().weight(1f), contentAlignment = Alignment.TopCenter) {
        val body = Modifier.widthIn(max = 720.dp).fillMaxWidth().fillMaxHeight().padding(horizontal = 16.dp)
        Column(if (scroll) body.verticalScroll(rememberScrollState()).padding(top = 4.dp) else body.padding(top = 4.dp).imePadding(), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            message?.let { Notice(it, Modifier.clickable(role = Role.Button, onClick = onDismiss)) }
            content()
            Box(Modifier.size(4.dp))
        }
    }
    if (tab != null) BottomBar(tab, onTab)
}

/** The five tabs, each as wide as its name (so "Gamemode" fits on a 360 dp phone), spread evenly. */
@Composable
fun BottomBar(tab: Int, onTab: (Int) -> Unit) = Row(
    Modifier.fillMaxWidth().background(Kos.S1).navigationBarsPadding().padding(top = 10.dp, bottom = 14.dp), horizontalArrangement = Arrangement.SpaceEvenly,
) {
    TABS.forEachIndexed { i, name ->
        val on = i == tab
        Column(
            Modifier.widthIn(min = 56.dp).clip(RoundedCornerShape(12.dp)).semantics { selected = on }.clickable(role = Role.Tab) { onTab(i) }.padding(vertical = 4.dp, horizontal = 4.dp),
            horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(6.dp),
        ) {
            Canvas(Modifier.size(20.dp, 3.dp)) { if (on) drawRoundRect(Kos.Go, cornerRadius = androidx.compose.ui.geometry.CornerRadius(size.height)) }
            T(name, bold = on, color = if (on) Kos.Text else Kos.Muted, maxLines = 1)
        }
    }
}

private fun footer(openedMs: Long?, s: PcSession) = buildList {
    openedMs?.let { add("Opened in $it ms") }
    s.gamemodeAckMs?.let { add("gamemode answered in $it ms") }
    s.gamemodeSeenMs?.let { add("confirmed in $it ms") }
}.joinToString(" · ")

/** The menu behind the dots: this PC, forgetting it, the libraries' licences, and how fast the app and the PC answered. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun SettingsSheet(pcName: String, footer: String, licences: () -> String, onForget: () -> Unit, onClose: () -> Unit) {
    var shown by remember { mutableStateOf<String?>(null) }
    ModalBottomSheet(onDismissRequest = onClose, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = Kos.S1) {
        Column(Modifier.fillMaxWidth().padding(start = 20.dp, end = 20.dp, bottom = 24.dp).navigationBarsPadding(), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            T(pcName.ifEmpty { "PC" }, size = Kos.Title, bold = true)
            T("Forget this PC deletes the pairing on this phone; revoke it in KOS Toolbox too.", color = Kos.Muted)
            T("Forget this PC", Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).background(Kos.S2).clickable(role = Role.Button, onClick = onForget).padding(12.dp),
                bold = true, color = Kos.Warn, align = TextAlign.Center)
            KButton(if (shown == null) "Licences" else "Hide licences") { shown = if (shown == null) licences() else null }
            shown?.let { T(it, Modifier.fillMaxWidth().aspectRatio(0.8f).verticalScroll(rememberScrollState()), color = Kos.Muted) }
            if (footer.isNotEmpty()) T(footer, color = Kos.Muted)
        }
    }
}

@Composable
private fun PairScreen(session: PcSession, activity: ComponentActivity) {
    var scanning by remember { mutableStateOf(false) }
    val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted -> scanning = granted }
    PairContent(scanning, { link -> session.pair(link) }, onScan = {
        if (ContextCompat.checkSelfPermission(activity, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) scanning = true
        else permission.launch(Manifest.permission.CAMERA)
    }, onCancel = { scanning = false }) {
        QrScanner(activity, Modifier.fillMaxWidth().aspectRatio(1f).clip(RoundedCornerShape(16.dp))) { code -> scanning = false; session.pair(code) }
    }
}

/** Pairing: scan the toolbox's QR code, or paste its link. */
@Composable
fun PairContent(scanning: Boolean, onPair: (String) -> Unit, onScan: () -> Unit, onCancel: () -> Unit, scanner: @Composable () -> Unit) {
    var pasted by remember { mutableStateOf("") }
    Column(Modifier.widthIn(max = 560.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        T("Pair with your PC", size = Kos.Title, bold = true)
        T("In KOS Toolbox, open System › Phone and turn the phone API on. Then scan its QR code. Phone and PC must be on the same network.",
            size = Kos.Body, color = Kos.Muted)
        if (scanning) { scanner(); KButton("Cancel", onClick = onCancel) }
        else KButton("Scan QR code", primary = true, onClick = onScan)
        Box(Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).background(Kos.S2).padding(12.dp)) {
            if (pasted.isEmpty()) T("Or paste the link (kos://pair?…)", color = Kos.Muted)
            BasicTextField(pasted, { pasted = it.take(512) }, singleLine = true, cursorBrush = SolidColor(Kos.Go),
                textStyle = TextStyle(color = Kos.Text, fontSize = Kos.Small, fontWeight = Kos.Regular),
                modifier = Modifier.fillMaxWidth().semantics { contentDescription = "Pairing link" })
        }
        KButton("Pair", enabled = pasted.isNotBlank()) { onPair(pasted) }
    }
}
