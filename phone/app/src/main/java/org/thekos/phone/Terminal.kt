package org.thekos.phone

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp

/** What the terminal tab says at the top right: before it opens, that it runs without administrator rights; then the time left. */
fun terminalLabel(r: Res, open: Boolean, leftMs: Long): String = when {
    !open -> r.s(R.string.term_not_elevated)
    leftMs >= 60_000 -> r.s(R.string.term_ends_min, (leftMs + 59_999) / 60_000)
    else -> r.s(R.string.term_ends_s, maxOf(0, (leftMs + 999) / 1000))
}

/**
 * The PIN set in KOS Toolbox, typed on a large keypad (6 to 12 digits, never saved on the phone). The PC opens the terminal only for a
 * phone allowed there and a standard Windows account.
 */
@Composable
fun TerminalPin(online: Boolean, onOpen: (String) -> Unit, initialPin: String = "") {
    var pin by remember { mutableStateOf(initialPin) }
    Column(Modifier.fillMaxWidth().padding(top = 16.dp), horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(20.dp)) {
        T(stringResource(R.string.term_pin_title), size = Kos.Body, bold = true)
        val typed = stringResource(R.string.term_pin_typed, pin.length)
        Row(horizontalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.semantics { contentDescription = typed }) {
            repeat(maxOf(6, pin.length)) { i -> Box(Modifier.size(width = 36.dp, height = 48.dp).clip(RoundedCornerShape(12.dp)).background(if (i < pin.length) Kos.S3 else Kos.S2)) }
        }
        Column(Modifier.widthIn(max = 420.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
            val keys = listOf("1", "2", "3", "4", "5", "6", "7", "8", "9", "Open", "0", "⌫") // "Open" and "⌫" are the keys' ids
            val openLabel = stringResource(R.string.term_open)
            val delete = stringResource(R.string.term_delete)
            for (row in keys.chunked(3)) Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                for (k in row) {
                    val enabled = when (k) { "Open" -> online && pin.length >= 6; "⌫" -> pin.isNotEmpty(); else -> pin.length < 12 }
                    T(if (k == "Open") openLabel else k, Modifier.weight(1f).heightIn(min = 56.dp).clip(RoundedCornerShape(16.dp)).background(Kos.S1)
                        .clickable(enabled = enabled, role = Role.Button) {
                            when (k) {
                                "Open" -> { onOpen(pin); pin = "" }
                                "⌫" -> pin = pin.dropLast(1)
                                else -> pin += k
                            }
                        }.semantics { if (k == "⌫") contentDescription = delete }.padding(vertical = 14.dp),
                        size = Kos.Title, bold = true, align = TextAlign.Center,
                        color = when { k == "Open" && enabled -> Kos.Go; enabled -> Kos.Text; else -> Kos.Muted })
                }
            }
        }
        T(stringResource(R.string.term_pin_help), color = Kos.Muted, align = TextAlign.Center)
    }
}

/** The PC's command prompt: its output in monospace on black (newest at the bottom), and one line to send. */
@Composable
fun TerminalSession(screen: String, online: Boolean, onSend: (String) -> Unit, onClose: () -> Unit, modifier: Modifier = Modifier) {
    var line by remember { mutableStateOf("") }
    val command = stringResource(R.string.term_command)
    val scroll = rememberScrollState()
    LaunchedEffect(screen) { scroll.scrollTo(scroll.maxValue) }
    Column(modifier, verticalArrangement = Arrangement.spacedBy(10.dp)) {
        Box(Modifier.fillMaxWidth().weight(1f).clip(RoundedCornerShape(12.dp)).background(Kos.TermBg).verticalScroll(scroll).padding(12.dp)) {
            androidx.compose.material3.Text(screen.ifEmpty { " " }, color = Kos.TermText, fontSize = Kos.Small, fontFamily = Kos.TermFont, fontWeight = Kos.Regular)
        }
        Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).background(Kos.S2).padding(start = 12.dp), verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.weight(1f).padding(vertical = 12.dp)) {
                if (line.isEmpty()) T(command, color = Kos.Muted)
                BasicTextField(
                    value = line, onValueChange = { line = it.replace("\n", "").take(900) }, singleLine = true,
                    textStyle = TextStyle(color = Kos.Text, fontSize = Kos.Small, fontFamily = Kos.TermFont, fontWeight = Kos.Regular), cursorBrush = SolidColor(Kos.Go),
                    keyboardOptions = KeyboardOptions(imeAction = ImeAction.Send),
                    keyboardActions = KeyboardActions(onSend = { if (online) { onSend(line); line = "" } }),
                    modifier = Modifier.fillMaxWidth().semantics { contentDescription = command },
                )
            }
            T(stringResource(R.string.term_send), Modifier.clip(RoundedCornerShape(12.dp)).clickable(enabled = online, role = Role.Button) { onSend(line); line = "" }.padding(14.dp),
                bold = true, color = if (online) Kos.Text else Kos.Muted)
        }
        T(stringResource(R.string.term_close), Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).clickable(enabled = online, role = Role.Button, onClick = onClose).padding(8.dp),
            color = Kos.Muted, align = TextAlign.Center)
    }
}
