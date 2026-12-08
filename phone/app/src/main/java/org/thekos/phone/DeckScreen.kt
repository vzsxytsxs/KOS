package org.thekos.phone

import android.graphics.BitmapFactory
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp

/**
 * The Stream Deck: what runs on the PC now as cards (a tap closes it), then every button as an app grid with the program's icon, ringed in
 * green while it runs (a tap opens it, or closes it when it runs). Holding any of them ends the program.
 */
@OptIn(ExperimentalFoundationApi::class)
@Composable
fun DeckScreen(deck: List<DeckItem>, running: List<String>, online: Boolean, onPress: (String, Boolean) -> Unit) {
    if (deck.isEmpty()) {
        KCard { T(stringResource(R.string.deck_empty), color = Kos.Muted) }
        return
    }
    val open = deck.filter { it.id in running }
    if (open.isNotEmpty()) {
        Section(stringResource(R.string.deck_running))
        for (pair in open.chunked(2)) Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            for (b in pair) {
                val description = stringResource(R.string.deck_running_description, b.name)
                Row(
                    Modifier.weight(1f).clip(RoundedCornerShape(16.dp)).background(Kos.S1)
                        .combinedClickable(enabled = online, role = Role.Button, onClick = { onPress(b.id, false) }, onLongClick = { onPress(b.id, true) })
                        .semantics { contentDescription = description }.padding(10.dp),
                    verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp),
                ) {
                    Icon(b, 36.dp, 10.dp)
                    Column(Modifier.weight(1f)) {
                        T(b.name, bold = true, maxLines = 1)
                        T(stringResource(R.string.deck_tap_to_close), color = Kos.Muted, maxLines = 1)
                    }
                }
            }
            if (pair.size == 1) Spacer(Modifier.weight(1f))
        }
    }
    Section(stringResource(R.string.deck_all), Modifier.padding(top = 6.dp))
    BoxWithConstraints {
        val columns = maxOf(4, (maxWidth / 96.dp).toInt())
        Column(verticalArrangement = Arrangement.spacedBy(14.dp)) {
            for (row in deck.chunked(columns)) Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                for (b in row) {
                    val on = b.id in running
                    val description = if (on) stringResource(R.string.deck_item_running, b.name) else b.name
                    Column(
                        Modifier.weight(1f).clip(RoundedCornerShape(12.dp))
                            .combinedClickable(enabled = online, role = Role.Button, onClick = { onPress(b.id, false) }, onLongClick = { onPress(b.id, true) })
                            .semantics { contentDescription = description },
                        horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(6.dp),
                    ) {
                        // the ring: a gap in the background colour, then green
                        val ring = if (on) Modifier.border(2.dp, Kos.Go, RoundedCornerShape(20.dp)).padding(4.dp) else Modifier.padding(4.dp)
                        Box(ring) { Icon(b, 58.dp, 16.dp) }
                        T(b.name, maxLines = 1, align = TextAlign.Center)
                    }
                }
                repeat(columns - row.size) { Spacer(Modifier.weight(1f)) }
            }
        }
    }
    T(stringResource(R.string.deck_footer), Modifier.fillMaxWidth().padding(top = 8.dp), color = Kos.Muted, align = TextAlign.Center)
}

/** The program's icon from the PC (a PNG), or a plain tile with its initial. */
@Composable
private fun Icon(b: DeckItem, size: Dp, radius: Dp) {
    val image = remember(b.id, b.icon) { b.icon?.let { BitmapFactory.decodeByteArray(it, 0, it.size)?.asImageBitmap() } }
    val shape = RoundedCornerShape(radius)
    if (image != null) Image(image, contentDescription = null, modifier = Modifier.size(size).clip(shape))
    else Box(Modifier.size(size).clip(shape).background(Kos.S3), contentAlignment = Alignment.Center) {
        T(b.name.take(1).uppercase(), size = if (size >= 48.dp) Kos.Title else Kos.Small, bold = true, color = Kos.Muted)
    }
}
