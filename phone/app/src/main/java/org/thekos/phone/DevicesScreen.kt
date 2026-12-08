package org.thekos.phone

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.unit.dp

/** DPI steps offered as chips (each one the device takes), with the device's own value added when it is another. */
internal fun dpiStages(d: Peripheral): List<Int> {
    val min = d.dpiMin ?: return listOfNotNull(d.dpi)
    val max = d.dpiMax ?: return listOfNotNull(d.dpi)
    val step = d.dpiStep?.takeIf { it > 0 } ?: 1
    return (listOf(400, 800, 1600, 3200).filter { it in min..max && (it - min) % step == 0 } + listOfNotNull(d.dpi)).distinct().sorted()
}

internal val EFFECTS = listOf("off", "static", "breathing", "spectrum")
/** Their names on screen, in the same order. */
private val EFFECT_NAMES = listOf(R.string.effect_off, R.string.effect_static, R.string.effect_breathing, R.string.effect_spectrum)

/**
 * One card per device KOS supports; a tap on its name opens DPI (steps), polling rate, onboard profile and the light (effect, colour,
 * brightness), as the PC allows for each. A dock showing the mouse battery says so in amber, with the button that turns that off.
 */
@Composable
fun DevicesScreen(devices: List<Peripheral>?, online: Boolean, onSet: (String, String, Int, Int?) -> Unit, onRefresh: () -> Unit) {
    if (devices == null) { KCard { T(stringResource(if (online) R.string.devices_reading else R.string.devices_offline), color = Kos.Muted) }; return }
    if (devices.isEmpty()) KCard { T(stringResource(R.string.devices_none), color = Kos.Muted) }
    val open = remember { mutableStateMapOf<String, Boolean>() }
    devices.forEachIndexed { i, d ->
        val expanded = open[d.id] ?: (i == 0)
        Device(d, expanded, online, { open[d.id] = !expanded }, onSet)
    }
    KButton(stringResource(R.string.devices_refresh), enabled = online, onClick = onRefresh)
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Device(d: Peripheral, expanded: Boolean, online: Boolean, onToggle: () -> Unit, onSet: (String, String, Int, Int?) -> Unit) = KCard(gap = 10.dp) {
    val openState = stringResource(if (expanded) R.string.device_open else R.string.device_closed)
    Row(
        Modifier.fillMaxWidth().clickable(role = Role.Button, onClick = onToggle).semantics { stateDescription = openState },
        verticalAlignment = Alignment.CenterVertically,
    ) {
        T(d.name, Modifier.weight(1f), bold = true, maxLines = 1)
        T(when {
            d.battery != null -> if (d.charging) stringResource(R.string.device_charging, d.battery) else "${d.battery} %"
            d.asleep -> stringResource(R.string.device_asleep)
            else -> d.kind
        }, color = Kos.Muted)
    }
    // before "asleep": the battery colours are the PC's option, not a write to the dock, so they work with the dock asleep too
    if (d.dockBattery) {
        Notice(stringResource(R.string.dock_battery_shown))
        if ("dockBattery" in d.settings) KButton(stringResource(R.string.dock_battery_off), enabled = online) { onSet(d.id, "dockBattery", 0, null) }
        else T(stringResource(R.string.dock_battery_off_toolbox), color = Kos.Muted)
    } else if ("dockBattery" in d.settings) KButton(stringResource(R.string.dock_battery_on), enabled = online) { onSet(d.id, "dockBattery", 1, null) }
    if (d.asleep) { T(stringResource(R.string.device_no_answer), color = Kos.Muted); return@KCard }
    if (!expanded) return@KCard
    if ("dpi" in d.settings && d.dpi != null) {
        Section(stringResource(R.string.device_dpi))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            for (v in dpiStages(d)) {
                val on = v == d.dpi
                T(v.toString(), Modifier.clip(RoundedCornerShape(8.dp)).background(if (on) Kos.Text else Kos.S2)
                    .clickable(enabled = online && !on, role = Role.Button) { onSet(d.id, "dpi", v, null) }.padding(horizontal = 12.dp, vertical = 8.dp),
                    bold = on, color = if (on) Kos.Bg else Kos.Muted)
            }
        }
    }
    if ("polling" in d.settings && d.pollingRates.isNotEmpty()) {
        Section(stringResource(R.string.device_polling))
        Seg(d.pollingRates.map { it.toString() }, d.pollingRates.indexOf(d.pollingHz), enabled = online) { onSet(d.id, "polling", d.pollingRates[it], null) }
    }
    if ("profile" in d.settings && d.profiles != null) {
        Section(stringResource(R.string.device_profile))
        Seg((1..d.profiles).map { it.toString() }, (d.profile ?: 0) - 1, enabled = online, perRow = 5) { onSet(d.id, "profile", it + 1, null) }
    }
    if ("lighting" in d.settings) {
        Section(stringResource(R.string.device_lighting))
        Seg(EFFECT_NAMES.map { stringResource(it) }, EFFECTS.indexOf(d.effect), enabled = online) { onSet(d.id, "lighting", it, d.color) }
        if (d.effect == "static" || d.effect == "breathing") Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            for (c in Kos.Swatches) {
                val on = c == d.color
                val colour = stringResource(R.string.device_colour, c)
                Box(
                    Modifier.size(34.dp).then(if (on) Modifier.border(2.dp, Kos.Text, CircleShape) else Modifier).padding(4.dp).clip(CircleShape)
                        .background(Kos.swatch(c)).clickable(enabled = online && !on, role = Role.Button) { onSet(d.id, "lighting", EFFECTS.indexOf(d.effect), c) }
                        .semantics { contentDescription = colour },
                )
            }
        }
    }
    if ("brightness" in d.settings && d.brightness != null) {
        var level by remember(d.id, d.brightness) { mutableStateOf(d.brightness.toFloat()) }
        Slider(
            value = level, onValueChange = { level = it }, valueRange = 0f..100f, enabled = online,
            onValueChangeFinished = { if (level.toInt() != d.brightness) onSet(d.id, "brightness", level.toInt(), null) },
            colors = SliderDefaults.colors(thumbColor = Kos.Text, activeTrackColor = Kos.Text, inactiveTrackColor = Kos.S3),
        )
        T(stringResource(R.string.device_brightness, level.toInt()), color = Kos.Muted)
    }
}
