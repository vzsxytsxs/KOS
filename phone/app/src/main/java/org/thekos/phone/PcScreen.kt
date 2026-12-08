package org.thekos.phone

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import java.util.Locale

/**
 * The PC: the game with its FPS and frame time, gamemode with its profile and switch inside the same block, the loads as bars, the
 * temperatures and the GPU clock, and the profile. Stateless (the screenshot tests draw it with made-up states).
 */
@Composable
fun PcScreen(s: PcState, online: Boolean, pending: Boolean?, onGamemode: (Boolean) -> Unit, onProfile: (Int) -> Unit) {
    for (alert in Alerts.of(s)) Notice(when (alert) {
        Alert.GpuHot -> "GPU at ${s.gpuTemp} °C: it's running hot."
        Alert.CpuHot -> "CPU at ${s.cpuTemp} °C: it's running hot."
        Alert.GameHung -> "${s.game.ifEmpty { "The game" }} isn't responding."
    })
    KCard(padding = 16.dp, gap = 14.dp) {
        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.Bottom) {
            Column(Modifier.weight(1f)) {
                T(s.game.ifEmpty { "No game in front" }, color = Kos.Muted, maxLines = 1)
                T(if (s.fps < 0) "–" else s.fps.toString(), size = Kos.Big, bold = true)
                T("FPS", color = Kos.Muted)
            }
            Column(horizontalAlignment = Alignment.End) {
                T(if (s.frameTimeUs < 0) "–" else String.format(Locale.US, "%.1f ms", s.frameTimeUs / 1000.0), bold = true)
                T("frame time", color = Kos.Muted)
            }
        }
        val label = when (pending) { true -> "Turning gamemode on…"; false -> "Turning gamemode off…"; null -> if (s.gamemode) "Gamemode on" else "Gamemode off" }
        val on = s.gamemode
        Row(
            Modifier.fillMaxWidth().clip(RoundedCornerShape(16.dp)).background(if (on) Kos.Go else Kos.S2)
                .clickable(enabled = online && pending == null, role = Role.Switch) { onGamemode(!on) }
                .semantics { contentDescription = label }.padding(14.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Column(Modifier.weight(1f)) {
                T(label, bold = true, color = if (on) Kos.OnGo else Kos.Text)
                (if (on && s.gameProfile.isNotEmpty()) "${s.gameProfile} · this game's profile" else s.profiles.getOrNull(s.profile))
                    ?.let { T(it, color = if (on) Kos.OnGo else Kos.Muted, maxLines = 1) }
            }
            KSwitch(on, enabled = online && pending == null, onDark = on) { onGamemode(it) }
        }
    }
    KCard {
        Meter("CPU", pct(s.cpu), if (s.cpu < 0) "–" else "${s.cpu} %")
        Meter("GPU", pct(s.gpu), if (s.gpu < 0) "–" else "${s.gpu} %")
        Meter("RAM", ratio(s.ramUsedMb, s.ramTotalMb), gb(s.ramUsedMb))
        Meter("VRAM", ratio(s.vramUsedMb, s.vramTotalMb), gb(s.vramUsedMb))
    }
    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        Small("CPU", if (s.cpuTemp < 0) "–" else "${s.cpuTemp} °C")
        Small("GPU", if (s.gpuTemp < 0) "–" else "${s.gpuTemp} °C")
        Small("GPU clock", if (s.gpuClockMhz < 0) "–" else "${s.gpuClockMhz} MHz")
    }
    if (s.profiles.isNotEmpty()) Seg(s.profiles, s.profile, enabled = online, perRow = s.profiles.size.coerceIn(1, 3)) { onProfile(it) }
}

@Composable
private fun androidx.compose.foundation.layout.RowScope.Small(label: String, value: String) =
    Column(Modifier.weight(1f).clip(RoundedCornerShape(12.dp)).background(Kos.S2).padding(10.dp)) {
        T(label, color = Kos.Muted, maxLines = 1)
        T(value, bold = true, maxLines = 1)
    }

private fun pct(v: Int) = if (v < 0) null else v / 100f
private fun ratio(used: Int, total: Int) = if (used < 0 || total <= 0) null else used.toFloat() / total
private fun gb(mb: Int) = if (mb < 0) "–" else String.format(Locale.US, "%.1f GB", mb / 1024.0)

/** The top of every tab: its title, and what it says on the right (connection, profile, a hint). */
@Composable
fun TopBar(title: String, right: @Composable () -> Unit) = Row(
    Modifier.fillMaxWidth().padding(start = 18.dp, end = 10.dp, top = 14.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically,
) {
    T(title, Modifier.weight(1f), size = Kos.Title, bold = true, maxLines = 1)
    right()
}

@Composable
fun LinkLabel(link: Link) {
    val (color, text) = when (link) {
        Link.Online -> Kos.Go to "Connected"
        Link.Connecting -> Kos.Muted to "Connecting…"
        Link.Retrying -> Kos.Warn to "Reconnecting…"
        Link.Off -> Kos.Muted to "Not connected"
    }
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
        Dot(color)
        T(text, color = Kos.Muted, align = TextAlign.End)
    }
}
