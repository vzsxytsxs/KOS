package org.thekos.phone

import android.Manifest
import android.content.Context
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
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.core.content.ContextCompat
import kotlinx.coroutines.delay

/** Pair (scan or paste the toolbox's QR link), then five tabs: PC, Gamemode, Deck, Devices and Terminal. */
class MainActivity : ComponentActivity() {
    private lateinit var session: PcSession
    /** Process start to the first frame drawn, in milliseconds (shown in the settings menu). */
    private var openedMs by mutableStateOf<Long?>(null)

    override fun attachBaseContext(newBase: Context) = super.attachBaseContext(Language.wrap(newBase))

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        session = PcSession(Language.wrap(applicationContext)) // its messages in the app's language too, not the phone's
        setContent {
            LaunchedEffect(Unit) {
                withFrameNanos { }
                if (openedMs == null && savedInstanceState == null) { // rebuilt (a language change): not an opening, nothing to time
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

val TABS = listOf(R.string.tab_pc, R.string.tab_gamemode, R.string.tab_deck, R.string.tab_devices, R.string.tab_terminal)

@Composable
private fun App(session: PcSession, openedMs: Long?, activity: ComponentActivity) {
    if (session.saved == null) {
        Frame(null, {}, stringResource(R.string.app_name), { LinkLabel(session.link) }, session.message, session::dismissMessage) { PairScreen(session, activity) }
        return
    }
    var tab by rememberSaveable { mutableStateOf(0) }
    var gamemodeTab by rememberSaveable { mutableStateOf(0) }
    var deckTabSaved by rememberSaveable { mutableStateOf(0) }
    var settings by remember { mutableStateOf(false) }
    var panelSetup by rememberSaveable { mutableStateOf(false) }
    val s = session.state
    val online = session.link == Link.Online
    // a version 1 PC has only the Stream Deck: games and sound stay hidden (and are never asked for)
    val v2 = session.pcVersion >= 2
    val deckTab = if (v2) deckTabSaved else 0
    if (settings) SettingsSheet(session.pcName, footer(openedMs, session), { activity.assets.open("third-party.txt").bufferedReader().use { it.readText() } },
        onForget = { settings = false; session.forget() }, onClose = { settings = false }) { LanguageChoice(activity) }
    if (panelSetup) {
        Frame(null, {}, stringResource(R.string.panel_title), {}, null, {}) { PanelSetup(activity, session.panelOn, session::showOnPc) { panelSetup = false } }
        return
    }
    session.summary?.let { SessionSheet(it, session::dismissSummary) }
    // the terminal's time left, from when the PC last restarted its idle timer
    var now by remember { mutableLongStateOf(SystemClock.elapsedRealtime()) }
    LaunchedEffect(session.terminalOpen) { while (session.terminalOpen) { now = SystemClock.elapsedRealtime(); delay(1000) } }
    val title = if (tab == 0) session.pcName.ifEmpty { stringResource(R.string.tab_pc) } else stringResource(TABS[tab])
    val right: @Composable () -> Unit = when (tab) {
        0 -> { { Row(verticalAlignment = Alignment.CenterVertically) { LinkLabel(session.link); MoreButton { settings = true } } } }
        1 -> { { T(s.profiles.getOrNull(s.profile) ?: "", Modifier.padding(end = 8.dp), color = Kos.Muted, maxLines = 1) } }
        2 -> { { T(when (deckTab) { 0 -> stringResource(R.string.deck_hold_hint); 1 -> session.games?.let { stringResource(R.string.deck_games_count, it.size) } ?: ""; else -> "" }, Modifier.padding(end = 8.dp), color = Kos.Muted) } }
        3 -> { { T(session.devices?.let { list -> stringResource(R.string.devices_connected, list.count { !it.asleep }) } ?: "", Modifier.padding(end = 8.dp), color = Kos.Muted) } }
        else -> { { T(terminalLabel(res(), session.terminalOpen, TERMINAL_IDLE_MS - (now - session.terminalActiveAt)), Modifier.padding(end = 8.dp), color = Kos.Muted) } }
    }
    LaunchedEffect(tab, online) { if (tab == 3 && online && session.devices == null) session.refreshDevices() }
    // the library and the sound are read each time their tab is shown
    LaunchedEffect(tab, deckTab, online, v2) { if (tab == 2 && online && v2) when (deckTab) { 1 -> session.refreshGames(); 2 -> session.refreshAudio() } }
    val gamesShown = tab == 2 && deckTab == 1
    Frame(tab, { tab = it }, title, right, session.message, session::dismissMessage, scroll = !(tab == 4 && session.terminalOpen) && !gamesShown) {
        // on every tab while the PC's couch field waits; leaving it clears the field (a version 2 PC never says typing)
        if (online && session.pcVersion >= 3 && s.typing) TypeCard(s.typingLabel, online, session::typeText, session::typeEnter)
        val searching = session.link == Link.Searching
        if (!online && (searching || session.missing != null)) MissingCard(session.missing, searching, session::searchNow)
        when (tab) {
            0 -> {
                val pc = session.saved
                if (pc != null && pc.mac.isNotEmpty() && session.link in setOf(Link.Off, Link.Retrying, Link.Searching)) WakeCard(session.woke, session::wake)
                PcScreen(s, online, session.pendingGamemode, session::gamemode, session::profile)
                if (session.panelOn || (online && session.panel)) {
                    var ringing by remember { mutableStateOf(false) }
                    LaunchedEffect(Unit) { while (true) { ringing = PhonePanelService.running?.ringing() == true; delay(500) } }
                    val copy = remember { PanelItem.CLIP in PanelChoice.items(activity) } // read again when the part's own screen closes
                    PanelCard(session.panelOn, ringing, { PhonePanelService.running?.stopRinging() }, if (copy && session.pcVersion !in 1..4) ({ ShareToPc.sendCopied(activity) }) else null) { panelSetup = true }
                }
                if (online && session.power) PowerCard(online, session::powerAction)
                if (v2 && s.replay && session.clipAllowed) ClipCard(online, session::saveClip)
                if (v2 && session.shotAllowed) ShotCard(session.shot?.second, session.shotPending, online, Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q, session::takeShot, session::saveShot)
            }
            1 -> GamemodeScreen(s, session.optionTexts, online, gamemodeTab, { gamemodeTab = it }, session::option)
            2 -> {
                if (v2) Seg(listOf(stringResource(R.string.tab_deck), stringResource(R.string.deck_tab_games), stringResource(R.string.deck_tab_sound)), deckTab, perRow = 3) { deckTabSaved = it }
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
    TABS.forEachIndexed { i, id ->
        val name = stringResource(id)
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

@Composable
private fun footer(openedMs: Long?, s: PcSession) = buildList {
    openedMs?.let { add(stringResource(R.string.footer_opened, it)) }
    s.gamemodeAckMs?.let { add(stringResource(R.string.footer_answered, it)) }
    s.gamemodeSeenMs?.let { add(stringResource(R.string.footer_confirmed, it)) }
}.joinToString(" · ")

/** The menu behind the dots: this PC, forgetting it, the app's [language], the libraries' licences, and how fast the app and the PC answered. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun SettingsSheet(pcName: String, footer: String, licences: () -> String, onForget: () -> Unit, onClose: () -> Unit, language: @Composable () -> Unit) {
    var shown by remember { mutableStateOf<String?>(null) }
    ModalBottomSheet(onDismissRequest = onClose, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = Kos.S1) {
        Column(Modifier.fillMaxWidth().padding(start = 20.dp, end = 20.dp, bottom = 24.dp).navigationBarsPadding(), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            T(pcName.ifEmpty { stringResource(R.string.tab_pc) }, size = Kos.Title, bold = true)
            T(stringResource(R.string.settings_forget_help), color = Kos.Muted)
            T(stringResource(R.string.settings_forget), Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).background(Kos.S2).clickable(role = Role.Button, onClick = onForget).padding(12.dp),
                bold = true, color = Kos.Warn, align = TextAlign.Center)
            language()
            KButton(stringResource(if (shown == null) R.string.settings_licences else R.string.settings_hide_licences)) { shown = if (shown == null) licences() else null }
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
    LanguageChoice(activity)
}

/** Pairing: scan the toolbox's QR code, or paste its link. */
@Composable
fun PairContent(scanning: Boolean, onPair: (String) -> Unit, onScan: () -> Unit, onCancel: () -> Unit, scanner: @Composable () -> Unit) {
    var pasted by remember { mutableStateOf("") }
    val pairingLink = stringResource(R.string.pair_link)
    Column(Modifier.widthIn(max = 560.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        T(stringResource(R.string.pair_title), size = Kos.Title, bold = true)
        T(stringResource(R.string.pair_help), size = Kos.Body, color = Kos.Muted)
        if (scanning) { scanner(); KButton(stringResource(R.string.pair_cancel), onClick = onCancel) }
        else KButton(stringResource(R.string.pair_scan), primary = true, onClick = onScan)
        Box(Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).background(Kos.S2).padding(12.dp)) {
            if (pasted.isEmpty()) T(stringResource(R.string.pair_paste), color = Kos.Muted)
            BasicTextField(pasted, { pasted = it.take(512) }, singleLine = true, cursorBrush = SolidColor(Kos.Go),
                textStyle = TextStyle(color = Kos.Text, fontSize = Kos.Small, fontWeight = Kos.Regular),
                modifier = Modifier.fillMaxWidth().semantics { contentDescription = pairingLink })
        }
        KButton(stringResource(R.string.pair_button), enabled = pasted.isNotBlank()) { onPair(pasted) }
    }
}
