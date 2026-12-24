package org.thekos.phone

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.onLongClick
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.launch

/** How long a power button must be held before it sends. */
const val HOLD_MS = 1000

/**
 * A button that acts only after it is held for [HOLD_MS]: it fills in amber while held, and empties if let go early. With TalkBack, its
 * long-press action (double-tap and hold) does the same.
 */
@Composable
fun HoldButton(text: String, modifier: Modifier = Modifier, enabled: Boolean = true, onDone: () -> Unit) {
    val progress = remember { Animatable(0f) }
    val scope = rememberCoroutineScope()
    val done by rememberUpdatedState(onDone)
    val description = stringResource(R.string.hold_description, text)
    Box(
        modifier.clip(RoundedCornerShape(10.dp)).background(Kos.S3)
            .pointerInput(enabled) {
                if (enabled) detectTapGestures(onPress = {
                    val hold = scope.launch {
                        progress.animateTo(1f, tween(HOLD_MS, easing = LinearEasing))
                        done()
                        progress.snapTo(0f)
                    }
                    tryAwaitRelease()
                    if (hold.isActive) { hold.cancel(); scope.launch { progress.animateTo(0f, tween(150)) } }
                })
            }
            .semantics {
                role = Role.Button
                contentDescription = description
                if (enabled) onLongClick(text) { onDone(); true }
            },
        contentAlignment = Alignment.Center,
    ) {
        Canvas(Modifier.matchParentSize()) { drawRect(Kos.Warn, size = size.copy(width = size.width * progress.value)) }
        T(text, Modifier.fillMaxWidth().padding(12.dp), bold = true, color = if (!enabled) Kos.Muted else if (progress.value > 0.5f) Kos.Bg else Kos.Text, align = TextAlign.Center)
    }
}

/** Shut down, restart, sleep and lock: shown only when Power from the phone is on in KOS Toolbox; each one is held, not tapped. */
@Composable
fun PowerCard(online: Boolean, onPower: (String) -> Unit) = KCard(gap = 10.dp) {
    Section(stringResource(R.string.power_title))
    T(stringResource(R.string.power_help), color = Kos.Muted)
    val labels = Requests.POWER.zip(listOf(R.string.power_shutdown, R.string.power_restart, R.string.power_sleep, R.string.power_lock).map { stringResource(it) })
    for (row in labels.chunked(2)) Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        for ((action, label) in row) HoldButton(label, Modifier.weight(1f), enabled = online) { onPower(action) }
    }
}

/** The PC didn't answer: why that may be, and a search at once. Never "pair again": the pairing is still good. */
@Composable
fun MissingCard(why: Missing?, searching: Boolean, onSearch: () -> Unit) = KCard(gap = 10.dp) {
    Section(stringResource(if (searching) R.string.link_searching else R.string.missing_title))
    why?.let { T(stringResource(if (it == Missing.NoWifi) R.string.missing_no_wifi else R.string.missing_help), color = Kos.Muted) }
    KButton(stringResource(R.string.missing_search), enabled = !searching, onClick = onSearch)
}

/** While the PC doesn't answer: send it the Wake-on-LAN packet (the MAC it sent when it was last connected). */
@Composable
fun WakeCard(woke: String?, onWake: () -> Unit) = KCard(gap = 10.dp) {
    T(stringResource(R.string.wake_help), color = Kos.Muted)
    KButton(stringResource(R.string.wake_button), primary = true, onClick = onWake)
    woke?.let { T(it, color = Kos.Muted) }
}

/** Saves the last seconds the PC's instant replay holds (shown only while it records). */
@Composable
fun ClipCard(online: Boolean, onClip: () -> Unit) = KCard(gap = 10.dp) {
    KButton(stringResource(R.string.clip_button), primary = true, enabled = online, onClick = onClip)
    T(stringResource(R.string.clip_help), color = Kos.Muted)
}

/**
 * KOS couch mode on the PC waits for text: one line typed here goes to its field as it is typed ([onChange], the whole text each time),
 * Done on the keyboard or Send confirms it ([onEnter]). The field takes focus so the keyboard opens; it starts empty each time it shows.
 */
@Composable
fun TypeCard(label: String, online: Boolean, onChange: (String) -> Unit, onEnter: (String) -> Unit) = KCard(gap = 10.dp) {
    var text by remember { mutableStateOf("") }
    val focusRequester = remember { FocusRequester() }
    val title = stringResource(R.string.typing_title)
    Section(title)
    if (label.isNotEmpty()) T(label, color = Kos.Muted, maxLines = 1)
    Box(Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).background(Kos.S2).padding(12.dp)) {
        BasicTextField(
            value = text, onValueChange = { val t = Typing.clean(it); if (t != text) { text = t; onChange(t) } }, singleLine = true,
            textStyle = TextStyle(color = Kos.Text, fontSize = Kos.Body, fontWeight = Kos.Regular), cursorBrush = SolidColor(Kos.Go),
            keyboardOptions = KeyboardOptions(imeAction = ImeAction.Done),
            keyboardActions = KeyboardActions(onDone = { if (online) onEnter(text) }),
            modifier = Modifier.fillMaxWidth().focusRequester(focusRequester).semantics { contentDescription = label.ifEmpty { title } },
        )
    }
    KButton(stringResource(R.string.typing_send), primary = true, enabled = online) { onEnter(text) }
    LaunchedEffect(Unit) { focusRequester.requestFocus() }
}

/** A screenshot of the PC's screen, shown full width, with Save (Android 10 and newer: MediaStore, no permission). */
@Composable
fun ShotCard(shot: ImageBitmap?, pending: Boolean, online: Boolean, canSave: Boolean, onShot: () -> Unit, onSave: () -> Unit) = KCard(gap = 10.dp) {
    KButton(stringResource(if (pending) R.string.shot_pending else R.string.shot_button), enabled = online && !pending, onClick = onShot)
    if (shot != null) {
        Image(shot, contentDescription = stringResource(R.string.shot_description), Modifier.fillMaxWidth().aspectRatio(shot.width.toFloat() / shot.height.coerceAtLeast(1)).clip(RoundedCornerShape(10.dp)))
        if (canSave) KButton(stringResource(R.string.shot_save), onClick = onSave)
    }
}

/** The summary the PC sends when gamemode turns off: the game, the time, FPS and 1 % low, the average temperatures (unknown ones left out). */
@Composable
fun SessionContent(s: SessionSummary) =
    Column(Modifier.fillMaxWidth().padding(start = 20.dp, end = 20.dp, bottom = 28.dp).navigationBarsPadding(), verticalArrangement = Arrangement.spacedBy(10.dp)) {
        T(stringResource(R.string.session_ended), color = Kos.Muted)
        T(s.game.ifEmpty { stringResource(R.string.tab_gamemode) }, size = Kos.Title, bold = true)
        for ((label, value) in s.lines(res())) Row(Modifier.fillMaxWidth()) {
            T(label, Modifier.weight(1f), color = Kos.Muted)
            T(value, bold = true)
        }
        if (s.summary.isNotEmpty()) T(s.summary, size = Kos.Body)
    }

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun SessionSheet(s: SessionSummary, onClose: () -> Unit) =
    ModalBottomSheet(onDismissRequest = onClose, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = Kos.S1) { SessionContent(s) }
