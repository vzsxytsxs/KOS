package org.thekos.phone

import android.Manifest
import android.app.NotificationManager
import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import androidx.core.content.ContextCompat
import kotlinx.coroutines.delay

/** What the person gave the app, read from Android each time. */
data class PanelAccess(val notifications: Boolean, val post: Boolean, val dnd: Boolean) {
    companion object {
        fun notifications(c: Context) = Settings.Secure.getString(c.contentResolver, "enabled_notification_listeners").orEmpty().split(':')
            .any { android.content.ComponentName.unflattenFromString(it) == KosNotifications.component(c) }

        fun read(c: Context) = PanelAccess(
            notifications(c),
            Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU || ContextCompat.checkSelfPermission(c, Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED,
            c.getSystemService(NotificationManager::class.java).isNotificationPolicyAccessGranted,
        )
    }
}

/** On the PC tab, only when the PC's panel is on (or this was turned on before): what it is, its state, and the way in. */
@Composable
fun PanelCard(on: Boolean, ringing: Boolean, onStopRinging: () -> Unit, onOpen: () -> Unit) = KCard(gap = 10.dp) {
    if (ringing) KButton(stringResource(R.string.panel_ring_stop), primary = true, onClick = onStopRinging)
    Section(stringResource(R.string.panel_title))
    T(stringResource(if (on) R.string.panel_card_on else R.string.panel_card_off), color = Kos.Muted)
    KButton(stringResource(if (on) R.string.panel_card_change else R.string.panel_card_see), onClick = onOpen)
}

/** Before anything is asked: what shows on the PC, the battery, the fixed notification. Once on: each access, what it is for and its state. */
@Composable
fun PanelContent(
    on: Boolean, pcOff: Boolean, access: PanelAccess, asksPost: Boolean, restricts: Boolean, onSet: (Boolean) -> Unit,
    onNotifications: () -> Unit, onPost: () -> Unit, onDnd: () -> Unit, onAppInfo: () -> Unit,
) = Column(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(12.dp)) {
    KCard(gap = 10.dp) {
        T(stringResource(R.string.panel_what), size = Kos.Body)
        T(stringResource(R.string.panel_local), color = Kos.Muted)
        T(stringResource(R.string.panel_battery), color = Kos.Warn, bold = true)
        T(stringResource(R.string.panel_fixed), color = Kos.Muted)
        if (on && pcOff) T(stringResource(R.string.panel_pc_off), color = Kos.Warn)
        KButton(stringResource(if (on) R.string.panel_turn_off else R.string.panel_turn_on), primary = !on) { onSet(!on) }
    }
    if (on) {
        T(stringResource(R.string.panel_access_help), color = Kos.Muted)
        Access(R.string.panel_access_notifications, R.string.panel_access_notifications_why, access.notifications, onNotifications)
        if (restricts && !access.notifications) KCard(gap = 10.dp) {
            Section(stringResource(R.string.panel_restricted))
            T(stringResource(R.string.panel_restricted_how), color = Kos.Muted)
            KButton(stringResource(R.string.panel_restricted_open), onClick = onAppInfo)
        }
        if (asksPost) Access(R.string.panel_access_post, R.string.panel_access_post_why, access.post, onPost)
        Access(R.string.panel_access_dnd, R.string.panel_access_dnd_why, access.dnd, onDnd)
    }
}

@Composable
private fun Access(name: Int, why: Int, given: Boolean, onOpen: () -> Unit) = KCard(gap = 10.dp) {
    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
        T(stringResource(name), Modifier.weight(1f).padding(end = 12.dp), bold = true)
        T(stringResource(if (given) R.string.panel_given else R.string.panel_not_given), color = if (given) Kos.Go else Kos.Muted)
    }
    T(stringResource(why), color = Kos.Muted)
    KButton(stringResource(if (given) R.string.panel_change else R.string.panel_give), onClick = onOpen)
}

/** The screen on a real phone: the states are read again whenever the person comes back from Android's settings. */
@Composable
fun PanelSetup(activity: ComponentActivity, on: Boolean, onSet: (Boolean) -> Unit, onBack: () -> Unit) {
    var access by remember { mutableStateOf(PanelAccess.read(activity)) }
    var pcOff by remember { mutableStateOf(false) }
    LaunchedEffect(Unit) {
        while (true) { // only while this screen shows
            val now = PanelAccess.read(activity)
            if (now.notifications && !access.notifications) PhonePanelService.running?.listen()
            if (now != access) PhonePanelService.running?.changed()
            access = now
            pcOff = PanelChoice.gate(activity).pcOff
            delay(1000)
        }
    }
    BackHandler(onBack = onBack)
    val post = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { given ->
        if (!given) open(activity, Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, activity.packageName)) // refused twice, Android no longer asks
    }
    PanelContent(
        on, pcOff, access, asksPost = Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU, restricts = Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU, onSet,
        onNotifications = {
            val detail = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) Intent(Settings.ACTION_NOTIFICATION_LISTENER_DETAIL_SETTINGS)
                .putExtra(Settings.EXTRA_NOTIFICATION_LISTENER_COMPONENT_NAME, KosNotifications.component(activity).flattenToString()) else null
            if (detail == null || !open(activity, detail)) open(activity, Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS))
        },
        onPost = { if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) post.launch(Manifest.permission.POST_NOTIFICATIONS) },
        onDnd = { open(activity, Intent(Settings.ACTION_NOTIFICATION_POLICY_ACCESS_SETTINGS)) },
        onAppInfo = { open(activity, Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", activity.packageName, null))) },
    )
    KButton(stringResource(R.string.panel_back), onClick = onBack)
}

private fun open(activity: ComponentActivity, intent: Intent) = try { activity.startActivity(intent); true } catch (_: ActivityNotFoundException) { false } catch (_: SecurityException) { false }
