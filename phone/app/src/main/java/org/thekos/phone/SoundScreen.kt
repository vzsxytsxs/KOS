package org.thekos.phone

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp

/**
 * The PC's sound: the default output's volume and mute, the media keys, which output is the default, and each program playing sound.
 * A slider sends once, when it is let go (the PC answers with the sound read back).
 */
@Composable
fun SoundScreen(
    audio: Audio?, online: Boolean, onVolume: (Int, String?) -> Unit, onMute: (Boolean, String?) -> Unit, onOutput: (String) -> Unit, onMedia: (String) -> Unit,
) {
    if (audio == null) { KCard { T(stringResource(if (online) R.string.sound_reading else R.string.sound_offline), color = Kos.Muted) }; return }
    KCard(gap = 6.dp) {
        Section(stringResource(R.string.sound_volume))
        VolumeRow(null, audio.volume, audio.muted, online, onVolume, onMute)
        Row(Modifier.fillMaxWidth().padding(top = 6.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            for ((key, label) in Requests.MEDIA.zip(listOf(R.string.media_previous, R.string.media_play_pause, R.string.media_next).map { stringResource(it) })) KButton(label, Modifier.weight(1f), enabled = online) { onMedia(key) }
        }
    }
    if (audio.outputs.isNotEmpty()) KCard(gap = 4.dp) {
        Section(stringResource(R.string.sound_output))
        for (o in audio.outputs) Row(
            Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).background(if (o.default) Kos.S2 else Kos.S1)
                .semantics { selected = o.default }.clickable(enabled = online && !o.default, role = Role.RadioButton) { onOutput(o.id) }.padding(12.dp),
            verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            Dot(if (o.default) Kos.Go else Kos.S3)
            T(o.name, Modifier.weight(1f), bold = o.default, maxLines = 1)
        }
    }
    KCard(gap = 6.dp) {
        Section(stringResource(R.string.sound_programs))
        if (audio.apps.isEmpty()) T(stringResource(R.string.sound_no_programs), color = Kos.Muted)
        for (a in audio.apps) {
            T(a.name, Modifier.padding(top = 6.dp), maxLines = 1)
            VolumeRow(a.id, a.volume, a.muted, online, onVolume, onMute)
        }
    }
}

/** A slider (sent when let go) with its value, and a mute chip. [app] null: the default output. */
@Composable
private fun VolumeRow(app: String?, volume: Int, muted: Boolean, online: Boolean, onVolume: (Int, String?) -> Unit, onMute: (Boolean, String?) -> Unit) =
    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        var level by remember(app, volume) { mutableStateOf(volume.toFloat()) }
        Slider(
            value = level, onValueChange = { level = it }, valueRange = 0f..100f, enabled = online, modifier = Modifier.weight(1f),
            onValueChangeFinished = { if (level.toInt() != volume) onVolume(level.toInt(), app) },
            colors = SliderDefaults.colors(thumbColor = Kos.Text, activeTrackColor = if (muted) Kos.Muted else Kos.Text, inactiveTrackColor = Kos.S3),
        )
        T("${level.toInt()}", Modifier.width(32.dp), bold = true, align = TextAlign.End)
        val muteDescription = stringResource(if (muted) R.string.sound_muted_description else R.string.sound_mute)
        T(stringResource(if (muted) R.string.sound_muted else R.string.sound_mute), Modifier.width(72.dp).clip(RoundedCornerShape(8.dp)).background(if (muted) Kos.Text else Kos.S2)
            .clickable(enabled = online, role = Role.Switch) { onMute(!muted, app) }.semantics { contentDescription = muteDescription }
            .padding(vertical = 8.dp), bold = muted, color = if (muted) Kos.Bg else Kos.Muted, align = TextAlign.Center)
    }
