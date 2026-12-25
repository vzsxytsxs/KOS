package org.thekos.phone

import android.app.KeyguardManager
import android.app.Notification
import android.app.RemoteInput
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.Canvas
import android.media.MediaMetadata
import android.media.session.MediaController
import android.media.session.MediaSessionManager
import android.media.session.PlaybackState
import android.os.Build
import android.os.Bundle
import android.os.SystemClock
import android.service.notification.NotificationListenerService
import android.service.notification.StatusBarNotification
import java.io.ByteArrayOutputStream
import java.util.Base64

/**
 * Reads the notifications and what plays for the PC's panel, only while "Show on the PC" is on ([PhonePanelService]): off, it asks Android
 * to let go of it at once. Nothing is stored or logged. What Android itself hides from listeners (codes, from Android 15) stays hidden.
 */
class KosNotifications : NotificationListenerService() {
    private var controllers: List<MediaController> = emptyList()
    private val sessions = MediaSessionManager.OnActiveSessionsChangedListener { watch(it.orEmpty()) }
    private val playing = object : MediaController.Callback() {
        override fun onPlaybackStateChanged(state: PlaybackState?) = changed()
        override fun onMetadataChanged(metadata: MediaMetadata?) = changed()
    }
    private val manager by lazy { getSystemService(MediaSessionManager::class.java) }

    override fun onListenerConnected() {
        if (PhonePanelService.running == null) { requestUnbind(); return } // the access was given, but the panel is off
        current = this
        try {
            manager.addOnActiveSessionsChangedListener(sessions, component(this))
            watch(manager.getActiveSessions(component(this)))
        } catch (_: SecurityException) { } // the access was just taken away: no music, and onListenerDisconnected follows
        changed()
    }

    override fun onListenerDisconnected() {
        if (current == this) current = null
        manager.removeOnActiveSessionsChangedListener(sessions)
        watch(emptyList())
    }

    override fun onNotificationPosted(sbn: StatusBarNotification?) = changed()
    override fun onNotificationRemoved(sbn: StatusBarNotification?) = changed()

    private fun changed() { PhonePanelService.running?.changed() }

    private fun watch(now: List<MediaController>) {
        controllers.forEach { it.unregisterCallback(playing) }
        controllers = now
        now.forEach { it.registerCallback(playing) }
        changed()
    }

    private fun all(): List<StatusBarNotification> = try { activeNotifications?.toList().orEmpty() } catch (_: RuntimeException) { emptyList() } // not connected any more

    fun notes(): List<PanelNote> {
        val all = all().map { it to facts(it) }
        val groups = all.filter { !it.second.groupSummary }.map { it.second.group }.toSet()
        return all.filter { PanelFilter.shows(it.second, groups) }.map { (s, _) ->
            PanelNote(PanelLimits.id(s.key), PanelLimits.cut(label(s.packageName), PanelLimits.APP), PanelLimits.id(s.packageName).also { packages[it] = s.packageName },
                PanelLimits.cut(title(s.notification), PanelLimits.TITLE), PanelLimits.cut(text(s.notification), PanelLimits.TEXT), s.postTime, s.isClearable, input(s.notification) != null)
        }
    }

    /** The app that rings says so itself, in its notification: no permission of the phone's own calls is needed, and any calling app that does it Android's way works. */
    private fun ringing(): StatusBarNotification? = all().firstOrNull(::rings)

    private fun rings(s: StatusBarNotification): Boolean {
        val n = s.notification
        return n.category == Notification.CATEGORY_CALL && s.packageName != packageName && when (n.extras.getInt("android.callType", 0)) { // Notification.CallStyle's own (Android 12)
            1 -> true // incoming
            0 -> n.fullScreenIntent != null // an older way: the screen it opens over the lock; a call under way has none
            else -> false
        }
    }

    @Suppress("DEPRECATION") // the typed getParcelable is Android 13's
    private fun declines(n: Notification) = n.extras.getParcelable<android.app.PendingIntent>("android.declineIntent")

    fun call(silence: Boolean, silenced: Boolean): PanelCall {
        val s = ringing() ?: return PanelCall.NONE
        return PanelCall(PanelLimits.id(s.key), PanelLimits.cut(title(s.notification), PanelLimits.TITLE), declines(s.notification) != null, silence, silenced)
    }

    fun decline(id: String): Boolean {
        val s = ringing()?.takeIf { PanelLimits.id(it.key) == id } ?: return false
        return try { (declines(s.notification) ?: return false).send(); true } catch (_: android.app.PendingIntent.CanceledException) { false }
    }

    private fun facts(s: StatusBarNotification): NoteFacts {
        val n = s.notification
        fun flag(f: Int) = n.flags and f != 0
        return NoteFacts(
            own = s.packageName == packageName, ongoing = flag(Notification.FLAG_ONGOING_EVENT), foregroundService = flag(Notification.FLAG_FOREGROUND_SERVICE),
            groupSummary = flag(Notification.FLAG_GROUP_SUMMARY), group = s.groupKey,
            media = n.category == Notification.CATEGORY_TRANSPORT || rings(s) || n.extras.containsKey(Notification.EXTRA_MEDIA_SESSION),
            empty = title(n).isBlank() && text(n).isBlank(),
        )
    }

    private fun title(n: Notification) = (n.extras.getCharSequence(Notification.EXTRA_CONVERSATION_TITLE) ?: n.extras.getCharSequence(Notification.EXTRA_TITLE) ?: "").toString()

    private fun text(n: Notification): String {
        n.extras.getCharSequence(Notification.EXTRA_BIG_TEXT)?.let { if (it.isNotBlank()) return it.toString() }
        n.extras.getCharSequenceArray(Notification.EXTRA_TEXT_LINES)?.let { lines -> if (lines.isNotEmpty()) return lines.joinToString("\n") }
        return (n.extras.getCharSequence(Notification.EXTRA_TEXT) ?: "").toString()
    }

    private fun label(pkg: String) = try { packageManager.getApplicationLabel(packageManager.getApplicationInfo(pkg, 0)).toString() } catch (_: Exception) { pkg.substringAfterLast('.') } // an app Android doesn't let this one see

    /** What plays, or was paused in the last five minutes; the first one playing. */
    private fun player(): MediaController? {
        val now = SystemClock.elapsedRealtime()
        return controllers.firstOrNull { it.playbackState?.state in RUNNING }
            ?: controllers.firstOrNull { c -> c.playbackState?.let { it.state == PlaybackState.STATE_PAUSED && now - it.lastPositionUpdateTime < PAUSED_MS } == true }
    }

    fun media(): PanelMedia {
        val c = player() ?: return PanelMedia.NONE
        val m = c.metadata ?: return PanelMedia.NONE
        val title = m.getString(MediaMetadata.METADATA_KEY_TITLE) ?: m.getString(MediaMetadata.METADATA_KEY_DISPLAY_TITLE) ?: ""
        val artist = m.getString(MediaMetadata.METADATA_KEY_ARTIST) ?: m.getString(MediaMetadata.METADATA_KEY_ALBUM_ARTIST) ?: ""
        val s = c.playbackState
        return PanelMedia(PanelLimits.cut(title, PanelLimits.TITLE), PanelLimits.cut(artist, PanelLimits.TITLE), s?.state in RUNNING, (s?.actions ?: 0) and PlaybackState.ACTION_SKIP_TO_NEXT != 0L)
    }

    fun mediaKey(key: String): Boolean {
        val c = player() ?: return false
        if (key == "next") c.transportControls.skipToNext()
        else if (c.playbackState?.state in RUNNING) c.transportControls.pause() else c.transportControls.play()
        return true
    }

    fun dismiss(id: String): Boolean {
        val s = all().firstOrNull { it.isClearable && PanelLimits.id(it.key) == id } ?: return false
        cancelNotification(s.key)
        return true
    }

    /** Only those the PC was shown and that can be dismissed. */
    fun clear(): Boolean {
        val shown = notes().filter { it.clear }.map { it.id }.toSet()
        val keys = all().filter { it.isClearable && PanelLimits.id(it.key) in shown }.map { it.key }
        if (keys.isNotEmpty()) cancelNotifications(keys.toTypedArray())
        return true
    }

    /**
     * The answer action of the app that posted it: Android's own way, as the notification's reply field on the phone. One that its app
     * allows only on an unlocked phone isn't there while the phone is locked: Android's own screens hold that, not the action itself.
     */
    private fun input(n: Notification): Pair<Notification.Action, RemoteInput>? = n.actions?.firstNotNullOfOrNull { a ->
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S && a.isAuthenticationRequired && getSystemService(KeyguardManager::class.java).isDeviceLocked) null
        else a.remoteInputs?.firstOrNull { it.allowFreeFormInput }?.let { a to it }
    }

    fun reply(id: String, text: String): Boolean {
        val s = all().firstOrNull { PanelLimits.id(it.key) == id } ?: return false
        val (action, input) = input(s.notification) ?: return false
        val intent = Intent()
        RemoteInput.addResultsToIntent(action.remoteInputs, intent, Bundle().apply { putCharSequence(input.resultKey, text) })
        return try { action.actionIntent.send(this, 0, intent); true } catch (_: android.app.PendingIntent.CanceledException) { false }
    }

    companion object {
        private val RUNNING = setOf(PlaybackState.STATE_PLAYING, PlaybackState.STATE_BUFFERING)
        private const val PAUSED_MS = 5 * 60_000L

        @Volatile var current: KosNotifications? = null; private set
        private val packages = java.util.concurrent.ConcurrentHashMap<String, String>()

        fun component(context: Context) = ComponentName(context, KosNotifications::class.java)

        /** The app's icon as a small PNG in base64, or null (the PC then shows its own). */
        fun icon(context: Context, id: String): String? {
            val drawable = try { context.packageManager.getApplicationIcon(packages[id] ?: return null) } catch (_: Exception) { return null } // gone, or not visible
            for (px in intArrayOf(48, 32)) {
                val bitmap = Bitmap.createBitmap(px, px, Bitmap.Config.ARGB_8888)
                drawable.setBounds(0, 0, px, px)
                drawable.draw(Canvas(bitmap))
                val bytes = ByteArrayOutputStream().also { bitmap.compress(Bitmap.CompressFormat.PNG, 100, it) }.toByteArray()
                if (bytes.size <= PanelLimits.ICON_BYTES) return Base64.getEncoder().encodeToString(bytes)
            }
            return null
        }
    }
}
