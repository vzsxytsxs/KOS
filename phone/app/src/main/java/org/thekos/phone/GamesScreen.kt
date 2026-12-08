package org.thekos.phone

import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp

/**
 * The PC's game library as a grid of covers, newest played first (the PC's order); a tap starts the game through its launcher. The game
 * that turned gamemode on is ringed in green with its profile. Covers are asked for only while their tile is on screen, one at a time.
 */
@Composable
fun GamesScreen(
    games: List<Game>?, covers: Map<String, ImageBitmap?>, openId: String, openProfile: String, online: Boolean,
    onWant: (String) -> Unit, onCancel: (String) -> Unit, onPlay: (String) -> Unit, modifier: Modifier = Modifier,
) = Column(modifier, verticalArrangement = Arrangement.spacedBy(12.dp)) {
    if (games == null) { KCard { T(stringResource(if (online) R.string.games_reading else R.string.games_offline), color = Kos.Muted) }; return@Column }
    if (games.isEmpty()) { KCard { T(stringResource(R.string.games_none), color = Kos.Muted) }; return@Column }
    var search by remember { mutableStateOf("") }
    val searchGames = stringResource(R.string.games_search_description)
    Box(Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).background(Kos.S2).padding(12.dp)) {
        if (search.isEmpty()) T(stringResource(R.string.games_search, games.size), color = Kos.Muted)
        BasicTextField(search, { search = it.take(60) }, singleLine = true, cursorBrush = SolidColor(Kos.Go),
            textStyle = TextStyle(color = Kos.Text, fontSize = Kos.Small, fontWeight = Kos.Regular),
            modifier = Modifier.fillMaxWidth().semantics { contentDescription = searchGames })
    }
    val shown = if (search.isBlank()) games else games.filter { it.name.contains(search.trim(), ignoreCase = true) }
    LazyVerticalGrid(GridCells.Adaptive(96.dp), Modifier.fillMaxSize(), horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(14.dp)) {
        items(shown, key = { it.id }) { g ->
            DisposableEffect(g.id, online) {
                if (online && g.id !in covers) onWant(g.id)
                onDispose { onCancel(g.id) }
            }
            val open = g.id == openId
            val profile = openProfile.ifEmpty { g.profile }
            val description = stringResource(if (open) R.string.game_open_description else R.string.game_play_description, g.name)
            Column(
                Modifier.clip(RoundedCornerShape(12.dp)).clickable(enabled = online, role = Role.Button) { onPlay(g.id) }
                    .semantics { contentDescription = description },
                verticalArrangement = Arrangement.spacedBy(6.dp),
            ) {
                val ring = if (open) Modifier.border(2.dp, Kos.Go, RoundedCornerShape(14.dp)).padding(4.dp) else Modifier
                Box(ring) {
                    Box(Modifier.fillMaxWidth().aspectRatio(2f / 3f).clip(RoundedCornerShape(10.dp)).background(Kos.S3), contentAlignment = Alignment.Center) {
                        val cover = covers[g.id]
                        if (cover != null) Image(cover, contentDescription = null, Modifier.fillMaxSize(), contentScale = ContentScale.Crop)
                        else T(g.name, Modifier.padding(8.dp), bold = true, color = Kos.Muted, align = TextAlign.Center, maxLines = 4)
                    }
                }
                T(g.name, bold = open, maxLines = 1)
                T(if (open) stringResource(R.string.game_open_profile, profile.ifEmpty { stringResource(R.string.game_active_profile) }) else g.launcher + if (g.profile.isNotEmpty()) " · ${g.profile}" else "",
                    color = if (open) Kos.Go else Kos.Muted, maxLines = 1)
            }
        }
    }
}
