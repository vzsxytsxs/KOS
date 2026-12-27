package org.thekos.phone

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp

/** Gamemode: what the thread director does now (as the PC's Director page), and the options of the active profile. */
@Composable
fun GamemodeScreen(
    s: PcState, texts: List<OptionText>, online: Boolean, tab: Int, onTab: (Int) -> Unit, onOption: (String, Int) -> Unit,
    initialInfo: OptionText? = null,
) {
    Seg(listOf(stringResource(R.string.gamemode_tab_director), stringResource(R.string.gamemode_tab_options)), tab) { onTab(it) }
    if (tab == 0) Director(s) else Options(s, texts, online, onOption, initialInfo)
}

@Composable
private fun Director(s: PcState) {
    val d = s.director
    if (!d.active) {
        KCard { T(stringResource(if (s.gamemode) R.string.director_idle else R.string.director_off), color = Kos.Muted) }
        return
    }
    val own = d.grid.count { it.role == "Own" }
    KCard(gap = 4.dp) {
        T(stringResource(R.string.director_directing, d.game), bold = true)
        T(stringResource(if (own == 1) R.string.director_summary_one else R.string.director_summary_other, d.cores, own, d.load), color = Kos.Muted)
        // the load against the point where it widens
        Bar(if (d.widenAt > 0) d.load / d.widenAt.toFloat() else null, Modifier.padding(top = 8.dp), color = if (d.widened) Kos.Warn else Kos.Text)
        T(if (d.widened) stringResource(R.string.director_widened) else stringResource(R.string.director_widens_at, d.widenAt, d.widenSeconds), Modifier.padding(top = 6.dp), color = Kos.Muted)
    }
    if (d.grid.isNotEmpty()) BoxWithConstraints {
        val columns = maxOf(3, (maxWidth / 112.dp).toInt())
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            for (row in d.grid.chunked(columns)) Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                for (c in row) Core(c, Modifier.weight(1f))
                repeat(columns - row.size) { Spacer(Modifier.weight(1f)) }
            }
        }
    }
    if (d.threads.isNotEmpty()) KCard(gap = 8.dp) {
        Section(stringResource(R.string.director_threads))
        for (t in d.threads) Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
            T("${t.busy} %", Modifier.width(52.dp), bold = true)
            T(t.name.ifEmpty { stringResource(R.string.director_thread_id, t.tid) }, Modifier.weight(1f), maxLines = 1)
            T(if (t.cpu >= 0) stringResource(R.string.label_cpu_number, t.cpu) else t.decision, Modifier.padding(start = 10.dp).width(120.dp), color = Kos.Muted, maxLines = 1,
                align = androidx.compose.ui.text.style.TextAlign.End)
        }
    }
    if (d.moved.isNotEmpty() || d.lowered.isNotEmpty()) KCard(gap = 6.dp) {
        Section(stringResource(R.string.director_other_programs))
        if (d.moved.isNotEmpty()) T(stringResource(R.string.director_moved, d.moved.joinToString(", ")), color = Kos.Muted)
        if (d.lowered.isNotEmpty()) T(stringResource(R.string.director_lowered, d.lowered.joinToString(", ")), color = Kos.Muted)
    }
    if (d.history.isNotEmpty()) KCard(gap = 8.dp) {
        Section(stringResource(R.string.director_history))
        for (h in d.history.asReversed()) Row(Modifier.fillMaxWidth()) {
            // "HH:mm:ss text" from the PC
            val time = h.substringBefore(' ').takeIf { it.length == 8 && it[2] == ':' }
            T(time?.take(5) ?: "", Modifier.width(52.dp), color = Kos.Muted)
            T(if (time != null) h.substringAfter(' ') else h, Modifier.weight(1f))
        }
    }
}

/** One logical processor: the game's, a thread's own (raised, with its load), avoided (dashed), kept free, kept for the desktop compositor, or another program's. */
@Composable
private fun Core(c: DirectorCore, modifier: Modifier) {
    val shape = RoundedCornerShape(12.dp)
    val box = when (c.role) {
        "Own" -> modifier.clip(shape).background(Kos.S3).border(2.dp, Kos.Text, shape)
        "Avoided" -> modifier.drawBehind {
            drawRoundRect(Kos.Muted, cornerRadius = CornerRadius(12.dp.toPx()), style = Stroke(1.dp.toPx(), pathEffect = PathEffect.dashPathEffect(floatArrayOf(6f, 5f))))
        }
        else -> modifier.clip(shape).background(Kos.S2)
    }
    Column(box.heightIn(min = 62.dp).padding(9.dp)) {
        Row(Modifier.fillMaxWidth()) {
            T(stringResource(R.string.label_cpu_number, c.cpu), Modifier.weight(1f), color = Kos.Muted, maxLines = 1)
            if (c.role == "Own") T("${c.busy} %", color = Kos.Muted)
        }
        when (c.role) {
            "Own" -> T(c.thread.ifEmpty { stringResource(R.string.core_thread) }, bold = true, maxLines = 1)
            "Game" -> T(stringResource(R.string.core_game), maxLines = 1)
            "Avoided" -> T(stringResource(R.string.core_avoided), color = Kos.Muted, maxLines = 1)
            "Free" -> T(stringResource(R.string.core_free), color = Kos.Muted, maxLines = 1)
            "Compositor" -> T(stringResource(R.string.core_compositor), color = Kos.Muted, maxLines = 1)
            else -> T(stringResource(R.string.core_other), color = Kos.Muted, maxLines = 1)
        }
    }
}

/** The options, grouped as the PC's page groups them, "Turn on when a game starts" first; each "i" opens its explanation. */
@Composable
private fun Options(s: PcState, texts: List<OptionText>, online: Boolean, onOption: (String, Int) -> Unit, initialInfo: OptionText?) {
    var info by remember { mutableStateOf(initialInfo) }
    info?.let { InfoSheet(it.name, it.help) { info = null } }
    if (s.options.isEmpty()) {
        KCard { T(stringResource(if (online) R.string.options_waiting else R.string.options_offline), color = Kos.Muted) }
        return
    }
    val director = s.options["threadDirector"] == 1
    val sub = setOf("heavyThreads", "moveBackground", "normalizePriorities", "avoidInterrupts") // the director's own: only while it is on
    @Composable fun Line(o: OptionText) {
        val value = s.options[o.key] ?: return
        val enabled = online && (o.key !in sub || director)
        val held = if (o.key in s.held) stringResource(R.string.options_held) else null
        if (o.key == "heavyThreads") OptionRow(o.name, o.help, { info = o }, muted = true, note = held) {
            Seg(listOf(stringResource(R.string.heavy_auto), "1", "2", "3", "4"), value, Modifier.width(190.dp), enabled = enabled, perRow = 5) { onOption(o.key, it) }
        }
        else OptionRow(o.name, o.help, { info = o }, muted = !enabled, note = held) { KSwitch(value == 1, enabled) { onOption(o.key, if (it) 1 else 0) } }
    }
    texts.firstOrNull { it.key == "autoGamemode" }?.let { o ->
        val value = s.options[o.key]
        if (value != null) Column(Modifier.padding(horizontal = 2.dp)) {
            OptionRow(o.name, o.help, { info = o }, bold = true) { KSwitch(value == 1, online) { onOption(o.key, if (it) 1 else 0) } }
        }
    }
    for ((group, items) in texts.filter { it.key != "autoGamemode" }.groupBy { it.group }) {
        if (items.none { s.options.containsKey(it.key) }) continue
        KCard(gap = 0.dp) {
            Section(group, Modifier.padding(bottom = 4.dp))
            for (o in items) Line(o)
        }
    }
    T(stringResource(R.string.options_footer), color = Kos.Muted)
}
