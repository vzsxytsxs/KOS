package org.thekos.phone

import android.Manifest
import android.content.pm.PackageManager
import android.os.Bundle
import android.os.Process
import android.os.SystemClock
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.FilterChip
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Slider
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Tab
import androidx.compose.material3.TabRow
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.withFrameNanos
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import android.graphics.BitmapFactory
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat

/** One screen: pair (scan or paste the toolbox's QR link), then the PC's readings, gamemode, profiles and in-app warnings. */
class MainActivity : ComponentActivity() {
    private lateinit var session: PcSession
    /** Process start to the first frame drawn, in milliseconds (shown at the bottom). */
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
            MaterialTheme(colorScheme = darkColorScheme(background = Color(0xFF101010), surface = Color(0xFF1A1A1A), primary = Color(0xFFEDEDED), onPrimary = Color.Black)) {
                Surface(Modifier.fillMaxSize(), color = MaterialTheme.colorScheme.background) {
                    Box(Modifier.safeDrawingPadding()) { App(session, openedMs, this@MainActivity) }
                }
            }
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

@Composable
private fun App(session: PcSession, openedMs: Long?, activity: ComponentActivity) {
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        if (session.saved == null) PairScreen(session, activity) else {
            var tab by remember { mutableStateOf(0) }
            TabRow(selectedTabIndex = tab, containerColor = Color.Transparent) {
                TABS.forEachIndexed { i, name -> Tab(selected = tab == i, onClick = { tab = i }, text = { Text(name) }) }
            }
            when (tab) {
                0 -> Dashboard(session)
                1 -> GamemodeScreen(session)
                2 -> DeckScreen(session)
                3 -> DevicesScreen(session)
                else -> TerminalScreen(session)
            }
        }
        session.message?.let { Text(it, color = Color(0xFFFFB74D), fontSize = 14.sp) }
        Spacer(Modifier.height(8.dp))
        Text(footer(openedMs, session), color = Color.Gray, fontSize = 12.sp)
        // The libraries in the app and their license (assets/third-party.txt), read only when asked for.
        var licences by remember { mutableStateOf<String?>(null) }
        TextButton(onClick = { licences = if (licences == null) activity.assets.open("third-party.txt").bufferedReader().use { it.readText() } else null }) {
            Text(if (licences == null) "Licences" else "Hide licences", fontSize = 12.sp)
        }
        licences?.let { Text(it, color = Color.Gray, fontSize = 11.sp) }
    }
}

private val TABS = listOf("PC", "Gamemode", "Deck", "Devices", "Terminal")

/**
 * The PC's command prompt, as the logged-in user without administrator rights: opened with the PIN set in KOS Toolbox (only for phones
 * allowed there; it closes after 5 idle minutes). The PIN field is cleared once sent; the output stays only in memory.
 */
@Composable
private fun TerminalScreen(session: PcSession) {
    val online = session.link == Link.Online
    if (!session.terminalOpen) {
        var pin by remember { mutableStateOf("") }
        Text("The terminal must be on in KOS Toolbox (System › Phone › Terminal), with this phone allowed there.", color = Color.Gray, fontSize = 13.sp)
        OutlinedTextField(
            value = pin, onValueChange = { v -> pin = v.filter { it.isDigit() }.take(12) }, label = { Text("PIN") }, singleLine = true,
            visualTransformation = PasswordVisualTransformation(), keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.NumberPassword),
        )
        Button(enabled = online && pin.length >= 6, onClick = { session.termOpen(pin); pin = "" }) { Text("Open terminal") }
    } else {
        var line by remember { mutableStateOf("") }
        Text(
            session.terminal.ifEmpty { " " }, fontFamily = FontFamily.Monospace, fontSize = 12.sp, color = Color(0xFFE0E0E0),
            modifier = Modifier.fillMaxWidth().background(Color(0xFF101010), RoundedCornerShape(8.dp)).padding(8.dp),
        )
        OutlinedTextField(value = line, onValueChange = { line = it.replace("\n", "") }, label = { Text("Command") }, singleLine = true, modifier = Modifier.fillMaxWidth())
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Button(enabled = online, onClick = { session.termIn(line); line = "" }) { Text("Run") }
            OutlinedButton(enabled = online, onClick = { session.termClose() }) { Text("Close") }
        }
    }
}

private fun footer(openedMs: Long?, s: PcSession) = buildList {
    openedMs?.let { add("Opened in $it ms") }
    s.gamemodeAckMs?.let { add("gamemode answered in $it ms") }
    s.gamemodeSeenMs?.let { add("confirmed in $it ms") }
}.joinToString(" · ")

@Composable
private fun PairScreen(session: PcSession, activity: ComponentActivity) {
    var scanning by remember { mutableStateOf(false) }
    var pasted by remember { mutableStateOf("") }
    val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted -> scanning = granted }
    Text("Pair with your PC", fontSize = 22.sp, fontWeight = FontWeight.SemiBold)
    Text("In KOS Toolbox, open System › Phone and turn the phone API on. Then scan its QR code. Phone and PC must be on the same network.",
        color = Color.LightGray, fontSize = 14.sp)
    if (scanning) {
        QrScanner(activity, Modifier.fillMaxWidth().aspectRatio(1f)) { code -> scanning = false; session.pair(code) }
        TextButton(onClick = { scanning = false }) { Text("Cancel") }
    } else {
        Button(onClick = {
            if (ContextCompat.checkSelfPermission(activity, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) scanning = true
            else permission.launch(Manifest.permission.CAMERA)
        }, modifier = Modifier.fillMaxWidth()) { Text("Scan QR code") }
    }
    OutlinedTextField(value = pasted, onValueChange = { pasted = it.take(512) }, label = { Text("Or paste the link (kos://pair?…)") },
        singleLine = true, modifier = Modifier.fillMaxWidth())
    Button(onClick = { session.pair(pasted) }, enabled = pasted.isNotBlank(), modifier = Modifier.fillMaxWidth()) { Text("Pair") }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Dashboard(session: PcSession) {
    val s = session.state
    Row(verticalAlignment = Alignment.CenterVertically) {
        val (dot, text) = when (session.link) {
            Link.Online -> Color(0xFF66BB6A) to "Connected"
            Link.Connecting -> Color(0xFFBDBDBD) to "Connecting…"
            Link.Retrying -> Color(0xFFFFB74D) to "Reconnecting…"
            Link.Off -> Color(0xFF757575) to "Not connected"
        }
        Box(Modifier.size(10.dp).background(dot, CircleShape))
        Spacer(Modifier.width(8.dp))
        Text("${session.pcName.ifEmpty { "PC" }} · $text", fontSize = 16.sp)
    }
    for (alert in Alerts.of(s)) {
        val text = when (alert) {
            Alert.GpuHot -> "GPU at ${s.gpuTemp} °C: it's running hot."
            Alert.CpuHot -> "CPU at ${s.cpuTemp} °C: it's running hot."
            Alert.GameHung -> "${s.game.ifEmpty { "The game" }} isn't responding."
        }
        Text(text, color = Color.Black, fontWeight = FontWeight.SemiBold,
            modifier = Modifier.fillMaxWidth().background(Color(0xFFFFB74D), RoundedCornerShape(8.dp)).padding(12.dp))
    }
    if (s.game.isNotEmpty()) Text(s.game, fontSize = 18.sp, fontWeight = FontWeight.SemiBold)
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        Tile("FPS", n(s.fps))
        Tile("CPU", pct(s.cpu), deg(s.cpuTemp))
        Tile("GPU", pct(s.gpu), deg(s.gpuTemp))
        Tile("RAM", if (s.ramUsedMb < 0 || s.ramTotalMb <= 0) "–" else "%.1f GB".format(s.ramUsedMb / 1024.0), if (s.ramTotalMb > 0) "of %.0f GB".format(s.ramTotalMb / 1024.0) else "")
    }
    val online = session.link == Link.Online
    val pending = session.pendingGamemode
    Button(
        onClick = { session.gamemode(!s.gamemode) }, enabled = online && pending == null, modifier = Modifier.fillMaxWidth().height(64.dp),
        colors = if (s.gamemode) ButtonDefaults.buttonColors(containerColor = Color(0xFF66BB6A)) else ButtonDefaults.buttonColors(),
    ) { Text(if (pending != null) (if (pending) "Turning gamemode on…" else "Turning gamemode off…") else if (s.gamemode) "Gamemode on" else "Gamemode off", fontSize = 18.sp) }
    if (s.profiles.isNotEmpty()) {
        Text("Profile", color = Color.LightGray)
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            s.profiles.forEachIndexed { i, name -> FilterChip(selected = i == s.profile, onClick = { session.profile(i) }, enabled = online, label = { Text(name) }) }
        }
    }
    TextButton(onClick = { session.forget() }) { Text("Forget this PC") }
}

@Composable
private fun Tile(label: String, value: String, detail: String = "") {
    Column(Modifier.width(160.dp).background(Color(0xFF1E1E1E), RoundedCornerShape(10.dp)).padding(12.dp)) {
        Text(label, color = Color.Gray, fontSize = 13.sp)
        Text(value, fontSize = 26.sp, fontWeight = FontWeight.SemiBold)
        if (detail.isNotEmpty()) Text(detail, color = Color.LightGray, fontSize = 13.sp)
    }
}

private fun n(v: Int) = if (v < 0) "–" else v.toString()
private fun pct(v: Int) = if (v < 0) "–" else "$v %"
private fun deg(v: Int) = if (v < 0) "" else "$v °C"

/** The Stream Deck: the buttons set up in the PC's toolbox; lit while their program runs. Tap opens or closes politely, hold ends it. */
@OptIn(ExperimentalLayoutApi::class, ExperimentalFoundationApi::class)
@Composable
private fun DeckScreen(session: PcSession) {
    val online = session.link == Link.Online
    if (session.deck.isEmpty()) {
        Text("No buttons yet. Add them in KOS Toolbox, System › Phone › Stream Deck.", color = Color.LightGray, fontSize = 14.sp)
        return
    }
    Text("Tap: open, or close if it runs. Hold: end it.", color = Color.Gray, fontSize = 13.sp)
    FlowRow(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
        for (b in session.deck) {
            val running = b.id in session.state.running
            val icon = remember(b.id, b.icon) { b.icon?.let { BitmapFactory.decodeByteArray(it, 0, it.size)?.asImageBitmap() } }
            Column(
                Modifier.width(96.dp).background(Color(0xFF1E1E1E), RoundedCornerShape(12.dp))
                    .border(2.dp, if (running) Color(0xFF66BB6A) else Color.Transparent, RoundedCornerShape(12.dp))
                    .combinedClickable(enabled = online, onClick = { session.press(b.id, false) }, onLongClick = { session.press(b.id, true) })
                    .semantics { contentDescription = b.name + if (running) ", running" else "" }
                    .padding(10.dp),
                horizontalAlignment = Alignment.CenterHorizontally,
            ) {
                if (icon != null) Image(icon, contentDescription = null, modifier = Modifier.size(48.dp))
                else Box(Modifier.size(48.dp).background(Color(0xFF2A2A2A), RoundedCornerShape(8.dp)))
                Spacer(Modifier.height(6.dp))
                Text(b.name, fontSize = 12.sp, maxLines = 2, textAlign = TextAlign.Center)
            }
        }
    }
}
/** Gamemode live: on or off, the game, the profile, what the thread director does now, and the options the PC lets the phone change. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun GamemodeScreen(session: PcSession) {
    val s = session.state
    val online = session.link == Link.Online
    Text(if (s.gamemode) "Gamemode on" + (if (s.game.isNotEmpty()) " · " else "") else "Gamemode off", fontSize = 18.sp, fontWeight = FontWeight.SemiBold)
    s.profiles.getOrNull(s.profile)?.let { Text("Profile: $it", color = Color.LightGray) }
    val d = s.director
    Column(Modifier.fillMaxWidth().background(Color(0xFF1E1E1E), RoundedCornerShape(10.dp)).padding(12.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
        Text("Thread director", color = Color.Gray, fontSize = 13.sp)
        if (!d.active) Text(if (s.gamemode) "Not directing a game now." else "Directs the game while gamemode is on.", color = Color.LightGray, fontSize = 14.sp)
        else {
            Text("${d.game} · cores ${d.cores}" + if (d.widened) " (widened)" else "", fontSize = 15.sp)
            Text("Load on its cores: ${d.load} %", color = Color.LightGray, fontSize = 14.sp)
            for (t in d.threads) Text("${t.name.ifEmpty { "thread ${t.tid}" }} · ${t.busy} %" + (if (t.cpu >= 0) " · own core CPU ${t.cpu}" else "") + (if (t.decision.isNotEmpty()) " · ${t.decision}" else ""), fontSize = 13.sp)
            if (d.moved.isNotEmpty()) Text("Moved off its cores: " + d.moved.joinToString(", "), color = Color.LightGray, fontSize = 13.sp)
            if (d.lowered.isNotEmpty()) Text("Realtime lowered: " + d.lowered.joinToString(", "), color = Color.LightGray, fontSize = 13.sp)
            for (h in d.history) Text(h, color = Color.Gray, fontSize = 12.sp)
        }
    }
    if (s.options.isNotEmpty()) {
        Text("Options of this profile", color = Color.LightGray)
        Text("Saved on the PC as KOS Governor saves them; what gamemode changes is put back when it turns off.", color = Color.Gray, fontSize = 12.sp)
        for (o in session.optionTexts) {
            val key = o.key
            val label = o.name
            val value = s.options[key] ?: continue
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text(label, fontSize = 14.sp)
                    if (key in s.held) Text("Held off by anti-cheat compatibility", color = Color(0xFFFFB74D), fontSize = 12.sp)
                }
                if (key == "heavyThreads") FlowRow(horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                    for (n in 1..4) FilterChip(selected = value == n, onClick = { session.option(key, n) }, enabled = online, label = { Text("$n") })
                }
                else Switch(checked = value == 1, onCheckedChange = { session.option(key, if (it) 1 else 0) }, enabled = online)
            }
        }
    }
}
/** The PC's peripherals (the ones KOS supports): DPI, polling rate, onboard profile, lighting and brightness, as the PC allows for each. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun DevicesScreen(session: PcSession) {
    val online = session.link == Link.Online
    LaunchedEffect(online) { if (online && session.devices == null) session.refreshDevices() }
    Row(verticalAlignment = Alignment.CenterVertically) {
        Text("Mice, keyboards and docks KOS supports.", color = Color.Gray, fontSize = 13.sp, modifier = Modifier.weight(1f))
        TextButton(onClick = { session.refreshDevices() }, enabled = online) { Text("Refresh") }
    }
    val list = session.devices
    if (list == null) { Text("Reading…", color = Color.LightGray); return }
    if (list.isEmpty()) { Text("No supported device is connected to the PC.", color = Color.LightGray); return }
    for (d in list) Column(Modifier.fillMaxWidth().background(Color(0xFF1E1E1E), RoundedCornerShape(10.dp)).padding(12.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
        Text(d.name, fontSize = 16.sp, fontWeight = FontWeight.SemiBold)
        if (d.asleep) { Text("Didn't answer (asleep or unplugged).", color = Color.LightGray, fontSize = 13.sp); return@Column }
        if ("dpi" in d.settings && d.dpi != null) {
            var text by remember(d.id, d.dpi) { mutableStateOf(d.dpi.toString()) }
            Row(verticalAlignment = Alignment.CenterVertically) {
                OutlinedTextField(value = text, onValueChange = { text = it.filter(Char::isDigit).take(5) }, label = { Text("DPI (${d.dpiMin}–${d.dpiMax})") }, singleLine = true, modifier = Modifier.weight(1f))
                Spacer(Modifier.width(8.dp))
                OutlinedButton(onClick = { text.toIntOrNull()?.let { session.device(d.id, "dpi", it) } }, enabled = online && text.toIntOrNull() != d.dpi) { Text("Set") }
            }
        }
        if ("polling" in d.settings) {
            Text("Polling rate", color = Color.Gray, fontSize = 13.sp)
            FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                for (hz in d.pollingRates) FilterChip(selected = hz == d.pollingHz, onClick = { if (hz != d.pollingHz) session.device(d.id, "polling", hz) }, enabled = online, label = { Text("$hz Hz") })
            }
        }
        if ("profile" in d.settings && d.profiles != null) {
            Text("Onboard profile", color = Color.Gray, fontSize = 13.sp)
            FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                for (n in 1..d.profiles) FilterChip(selected = n == d.profile, onClick = { if (n != d.profile) session.device(d.id, "profile", n) }, enabled = online, label = { Text("$n") })
            }
        }
        if ("lighting" in d.settings) Lighting(session, d, online)
        else if (d.dockBattery) {
            Text("The dock is showing the mouse battery, so its light can't be changed.", color = Color(0xFFF0B24A), fontSize = 13.sp)
            if ("dockBattery" in d.settings) OutlinedButton(onClick = { session.device(d.id, "dockBattery", 0) }, enabled = online) { Text("Turn off battery on the dock") }
            else Text("Gamemode's profile shows it (KOS Toolbox, Peripherals).", color = Color.Gray, fontSize = 12.sp)
        }
        if ("brightness" in d.settings && d.brightness != null) {
            var level by remember(d.id, d.brightness) { mutableStateOf(d.brightness.toFloat()) }
            Text("Brightness ${level.toInt()} %", color = Color.Gray, fontSize = 13.sp)
            Slider(value = level, onValueChange = { level = it }, valueRange = 0f..100f, enabled = online,
                onValueChangeFinished = { if (level.toInt() != d.brightness) session.device(d.id, "brightness", level.toInt()) })
        }
    }
}

private val EFFECTS = listOf("off", "static", "breathing", "spectrum")
private val SWATCHES = listOf(0xFFFFFF, 0xFF0000, 0xFF8000, 0xFFFF00, 0x00FF00, 0x00FFFF, 0x0000FF, 0xFF00FF)

/** The light: an effect, and for static or breathing a colour (applied to the device at once). */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Lighting(session: PcSession, d: Peripheral, online: Boolean) {
    Text("Lighting", color = Color.Gray, fontSize = 13.sp)
    FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
        EFFECTS.forEachIndexed { i, name -> FilterChip(selected = d.effect == name, onClick = { session.device(d.id, "lighting", i, d.color) }, enabled = online, label = { Text(name.replaceFirstChar { it.uppercase() }) }) }
    }
    if (d.effect == "static" || d.effect == "breathing") FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        for (c in SWATCHES) Box(
            Modifier.size(32.dp).background(Color(0xFF000000 or c.toLong()), CircleShape)
                .border(2.dp, if (c == d.color) Color.White else Color.Transparent, CircleShape)
                .combinedClickableColor(online) { session.device(d.id, "lighting", EFFECTS.indexOf(d.effect), c) }
                .semantics { contentDescription = "Colour #%06X".format(c) }
        )
    }
}

@OptIn(ExperimentalFoundationApi::class)
private fun Modifier.combinedClickableColor(enabled: Boolean, onClick: () -> Unit) = combinedClickable(enabled = enabled, onClick = onClick)