package org.thekos.phone

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp

/** Text in one of the four sizes, Regular or Bold, in a theme colour. */
@Composable
fun T(
    text: String, modifier: Modifier = Modifier, size: androidx.compose.ui.unit.TextUnit = Kos.Small, bold: Boolean = false,
    color: Color = Kos.Text, maxLines: Int = Int.MAX_VALUE, align: TextAlign? = null,
) = Text(text, modifier, color = color, fontSize = size, fontWeight = if (bold) Kos.Bold else Kos.Regular, maxLines = maxLines,
    overflow = if (maxLines == Int.MAX_VALUE) TextOverflow.Clip else TextOverflow.Ellipsis, textAlign = align)

/** A surface: 16 dp corners, no border, no divider. */
@Composable
fun KCard(modifier: Modifier = Modifier, radius: Dp = 16.dp, color: Color = Kos.S1, padding: Dp = 14.dp, gap: Dp = 0.dp, content: @Composable ColumnScope.() -> Unit) =
    Column(modifier.fillMaxWidth().clip(RoundedCornerShape(radius)).background(color).padding(padding), verticalArrangement = Arrangement.spacedBy(gap), content = content)

/** The amber notice: a warning that needs the user (a hot GPU, a refused change, the dock showing the battery). */
@Composable
fun Notice(text: String, modifier: Modifier = Modifier) =
    T(text, modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).background(Kos.S2).padding(12.dp), color = Kos.Warn)

/** A full-width secondary button. */
@Composable
fun KButton(text: String, modifier: Modifier = Modifier, enabled: Boolean = true, primary: Boolean = false, onClick: () -> Unit) {
    val bg = if (primary) Kos.Go else Kos.S3
    val fg = if (primary) Kos.OnGo else Kos.Text
    T(text, modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).background(bg)
        .clickable(enabled = enabled, role = Role.Button, onClick = onClick).padding(12.dp),
        bold = true, color = if (enabled) fg else Kos.Muted, align = TextAlign.Center)
}

/** A segmented control: one choice of a few, the chosen one raised. More than [perRow] choices wrap onto more rows. */
@Composable
fun Seg(options: List<String>, selected: Int, modifier: Modifier = Modifier, enabled: Boolean = true, perRow: Int = 4, onSelect: (Int) -> Unit) {
    Column(modifier.clip(RoundedCornerShape(10.dp)).background(Kos.S2).padding(3.dp), verticalArrangement = Arrangement.spacedBy(3.dp)) {
        for (row in options.indices.chunked(perRow)) Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(3.dp)) {
            for (i in row) {
                val on = i == selected
                T(options[i], Modifier.weight(1f).clip(RoundedCornerShape(8.dp)).background(if (on) Kos.S3 else Kos.S2)
                    .semantics { this.selected = on }
                    .clickable(enabled = enabled && !on, role = Role.Tab) { onSelect(i) }.padding(vertical = 8.dp, horizontal = 4.dp),
                    bold = on, color = if (on) Kos.Text else Kos.Muted, align = TextAlign.Center, maxLines = 1)
            }
            repeat(perRow - row.size) { Box(Modifier.weight(1f)) } // a short last row keeps the others' widths
        }
    }
}

@Composable
fun KSwitch(checked: Boolean, enabled: Boolean = true, onDark: Boolean = false, onChange: (Boolean) -> Unit) = Switch(
    checked = checked, onCheckedChange = onChange, enabled = enabled,
    colors = if (onDark) SwitchDefaults.colors(checkedTrackColor = Kos.OnGo, checkedThumbColor = Kos.Go, checkedBorderColor = Kos.OnGo)
    else SwitchDefaults.colors(checkedTrackColor = Kos.Go, checkedThumbColor = Kos.OnGo, checkedBorderColor = Kos.Go,
        uncheckedTrackColor = Kos.S3, uncheckedThumbColor = Kos.Muted, uncheckedBorderColor = Kos.S3),
)

/** A load as a bar: the label, the bar, the value on the right. */
@Composable
fun Meter(label: String, fraction: Float?, value: String) = Row(Modifier.fillMaxWidth().padding(vertical = 7.dp), verticalAlignment = Alignment.CenterVertically) {
    T(label, Modifier.width(52.dp), color = Kos.Muted)
    Bar(fraction, Modifier.weight(1f).padding(horizontal = 10.dp), 8.dp)
    T(value, Modifier.width(72.dp), bold = true, align = TextAlign.End, maxLines = 1)
}

@Composable
fun Bar(fraction: Float?, modifier: Modifier = Modifier, height: Dp = 6.dp, color: Color = Kos.Text) =
    Canvas(modifier.fillMaxWidth().height(height)) {
        val r = CornerRadius(size.height / 2, size.height / 2)
        drawRoundRect(Kos.S3, cornerRadius = r)
        val f = (fraction ?: 0f).coerceIn(0f, 1f)
        if (f > 0f) drawRoundRect(color, size = size.copy(width = size.width * f), cornerRadius = r)
    }

/** A section title inside a card or a screen. */
@Composable
fun Section(text: String, modifier: Modifier = Modifier) = T(text, modifier, bold = true)

/** An option row: its name (with an "i" that opens its explanation), and its control on the right. */
@Composable
fun OptionRow(
    name: String, help: String?, onInfo: (() -> Unit)?, muted: Boolean = false, note: String? = null, bold: Boolean = false,
    control: @Composable RowScope.() -> Unit,
) =
    Row(Modifier.fillMaxWidth().heightIn(min = 48.dp).padding(vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f).padding(end = 12.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                T(name, Modifier.weight(1f, fill = false), bold = bold, color = if (muted) Kos.Muted else Kos.Text)
                if (help != null && onInfo != null) {
                    val about = stringResource(R.string.option_about, name)
                    T("i", Modifier.clip(RoundedCornerShape(8.dp)).clickable(role = Role.Button, onClick = onInfo)
                        .semantics { contentDescription = about }.padding(horizontal = 8.dp, vertical = 4.dp), bold = true, color = Kos.Muted)
                }
            }
            if (note != null) T(note, color = Kos.Warn)
        }
        control()
    }

/** The "i" sheet: an option's explanation, from the bottom. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun InfoSheet(title: String, text: String, onClose: () -> Unit) {
    ModalBottomSheet(onDismissRequest = onClose, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = Kos.S1) {
        InfoContent(title, text)
    }
}

@Composable
fun InfoContent(title: String, text: String) =
    Column(Modifier.fillMaxWidth().padding(start = 20.dp, end = 20.dp, bottom = 28.dp).navigationBarsPadding(), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        T(title, size = Kos.Title, bold = true)
        T(text, size = Kos.Body, color = Kos.Text)
    }

/** Three dots: the settings menu's button (drawn, so no icon library ships with the app). */
@Composable
fun MoreButton(onClick: () -> Unit) {
    val settings = stringResource(R.string.settings)
    Box(
        Modifier.size(40.dp).clip(RoundedCornerShape(12.dp)).clickable(role = Role.Button, onClick = onClick).semantics { contentDescription = settings },
        contentAlignment = Alignment.Center,
    ) {
        Canvas(Modifier.size(4.dp, 18.dp)) {
            for (i in 0..2) drawCircle(Kos.Text, radius = size.width / 2, center = androidx.compose.ui.geometry.Offset(size.width / 2, size.height * (0.1f + 0.4f * i)))
        }
    }
}

/** A dot for the connection: green online, amber reconnecting, grey otherwise. */
@Composable
fun Dot(color: Color) = Canvas(Modifier.size(8.dp)) { drawCircle(color) }

/** Fills the rest of a row or column. */
@Composable
fun RowScope.Fill() = Box(Modifier.weight(1f).fillMaxHeight())
