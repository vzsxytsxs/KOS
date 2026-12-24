package org.thekos.phone

import android.app.AlarmManager
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.ServiceInfo
import android.media.AudioAttributes
import android.media.AudioManager
import android.media.MediaPlayer
import android.media.RingtoneManager
import android.os.BatteryManager
import android.os.Build
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.PowerManager
import android.os.SystemClock
import android.service.notification.NotificationListenerService
import androidx.core.content.ContextCompat
import java.util.concurrent.Executors
import java.util.concurrent.RejectedExecutionException

/** "Show on the PC": chosen in the app, off by default, kept in the app's own storage. */
object PanelChoice {
    private const val FILE = "panel"
    private fun prefs(c: Context) = c.getSharedPreferences(FILE, Context.MODE_PRIVATE)

    fun on(c: Context) = prefs(c).getBoolean("on", false)
    /** The PC said its panel is off: nothing runs here until it says otherwise (the app asks when it is open). */
    fun pcOff(c: Context) = prefs(c).getBoolean("pcOff", false)
    fun setPcOff(c: Context, off: Boolean) = prefs(c).edit().putBoolean("pcOff", off).apply()

    fun set(c: Context, on: Boolean) {
        prefs(c).edit().putBoolean("on", on).putBoolean("pcOff", false).apply()
        if (on) PhonePanelService.start(c) else PhonePanelService.stop(c)
    }

    /** What the PC said while the app was open. */
    fun pcSays(c: Context, panel: Boolean) {
        if (!on(c)) return
        setPcOff(c, !panel)
        if (panel) PhonePanelService.start(c) else PhonePanelService.stop(c)
    }

    fun forget(c: Context) { PhonePanelService.stop(c); prefs(c).edit().clear().apply() }

    /** The networks where the PC answered the background connection, the last five. */
    fun home(c: Context): List<String> = prefs(c).getString("home", "")!!.split('\n').filter { it.isNotEmpty() }
    fun addHome(c: Context, keys: List<String>) = prefs(c).edit().putString("home", (keys + home(c)).distinct().take(5).joinToString("\n")).apply()

    /** The alarm volume before "Find", until it is put back (also after the app was killed while it rang). */
    fun volume(c: Context) = prefs(c).getInt("volume", -1)
    fun setVolume(c: Context, v: Int) = prefs(c).edit().putInt("volume", v).commit()
}

/**
 * The background connection for the PC's panel: a foreground service of the type "connectedDevice" (a device reached over the network; no
 * time limit, and it may start after a restart), with its notification. It keeps one connection of its own to the PC, apart from the open
 * app's, and sends only what changed. The PC asks "still there?" once a minute, which also wakes a sleeping phone; the phone sets no timer
 * while connected. Turned off here or on the PC: the service, its notification and the notification listener all go.
 */
class PhonePanelService : Service() {
    private val main = Handler(Looper.getMainLooper())
    private val sender = Executors.newSingleThreadExecutor { Thread(it, "kos-panel").apply { isDaemon = true } }
    private val mirror = PanelMirror { KosNotifications.icon(this, it) }
    private val retry = PanelRetry()
    private val strangers = Strangers()
    private lateinit var lans: Lans
    private lateinit var wake: PowerManager.WakeLock
    private var client: KosClient? = null
    private var online = false
    private var networks: List<String>? = null
    private var gathering = false
    private var screenTryAt = 0L
    private lateinit var ringer: Ringer

    private val events = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            if (intent.action != Intent.ACTION_SCREEN_ON) { changed(); return }
            // the PC may have been turned on meanwhile: one look when the phone is picked up, at home only
            val now = SystemClock.elapsedRealtime()
            if (!online && client == null && atHome() && now - screenTryAt > 30_000) { screenTryAt = now; attempt(false) }
        }
    }

    override fun attachBaseContext(base: Context) = super.attachBaseContext(Language.wrap(base))
    override fun onBind(intent: Intent?): IBinder? = null

    override fun onCreate() {
        super.onCreate()
        running = this
        ringer = Ringer(this) { showNotification(); changed() }
        lans = Lans(this) { main.post { networkChanged() } }
        wake = getSystemService(PowerManager::class.java).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "kos:panel").apply { setReferenceCounted(false) }
        val filter = IntentFilter().apply {
            addAction(Intent.ACTION_BATTERY_CHANGED)
            addAction(Intent.ACTION_SCREEN_ON)
            addAction(NotificationManager.ACTION_INTERRUPTION_FILTER_CHANGED)
            addAction(NotificationManager.ACTION_NOTIFICATION_POLICY_ACCESS_GRANTED_CHANGED)
        }
        ContextCompat.registerReceiver(this, events, filter, ContextCompat.RECEIVER_NOT_EXPORTED) // Android's own broadcasts still come
        lans.start()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (!foreground() || !PanelChoice.on(this) || PanelChoice.pcOff(this)) { stopSelf(); return START_NOT_STICKY }
        when (intent?.action) {
            STOP_RING -> ringer.stop()
            OFF -> { PanelChoice.set(this, false); return START_NOT_STICKY }
            RETRY -> if (client == null) attempt(retry.search(atHome()))
            else -> { // turned on, the app opened, the phone restarted
                listen()
                retry.changed()
                if (client == null) attempt(intent?.getBooleanExtra(IN_FRONT, false) == true || atHome())
            }
        }
        return START_STICKY
    }

    /** False when Android refuses the foreground (a restart of the service it doesn't allow): the app starts it again when it opens. */
    private fun foreground(): Boolean = try {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) startForeground(NOTE, notification(), ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE)
        else startForeground(NOTE, notification())
        true
    } catch (_: IllegalStateException) { false } catch (_: SecurityException) { false }

    override fun onDestroy() {
        running = null
        ringer.stop()
        getSystemService(AlarmManager::class.java).cancel(retryIntent())
        main.removeCallbacksAndMessages(null)
        lans.stop()
        unregisterReceiver(events)
        val c = client
        client = null
        sender.execute { c?.close() } // closing a socket is network work: not on the main thread; the PC forgets the phone at once
        sender.shutdown()
        KosNotifications.current?.requestUnbind()
        getSystemService(NotificationManager::class.java).cancel(RING_NOTE)
        super.onDestroy()
    }

    /** Android binds the listener by itself once the access is given; after an unbind it has to be asked. */
    fun listen() {
        if (KosNotifications.current == null && PanelAccess.notifications(this))
            try { NotificationListenerService.requestRebind(KosNotifications.component(this)) } catch (_: RuntimeException) { } // it comes by itself
    }

    // ---------- the connection ----------
    private fun atHome(): Boolean { val home = PanelChoice.home(this); return lans.keys().any { it in home } }

    private fun networkChanged() {
        val now = lans.keys()
        val before = networks.orEmpty()
        if (now == networks) return
        networks = now
        strangers.clear()
        retry.changed()
        val c = client
        if (c != null && before.any { it !in now }) { // its network is gone: a dead connection would only show minutes later
            client = null
            online = false
            showNotification()
            sender.execute { c.close() }
        }
        if (now.isNotEmpty() && client == null) attempt(atHome())
    }

    private fun attempt(search: Boolean) {
        getSystemService(AlarmManager::class.java).cancel(retryIntent())
        val pc = Saved.load(this) ?: run { stopSelf(); return }
        if (networks == null) networks = lans.keys()
        if (networks.isNullOrEmpty()) return // no Wi-Fi: the next network brings the next try
        val e = Events()
        val c = KosClient(pc.fingerprint, e, strangers = strangers, link = true)
        e.owner = c
        client = c
        Thread({
            try {
                val host = c.reach(pc.hosts, pc.port, { if (search) lans.places() else emptyList() })
                // the pairing may have been forgotten or made again meanwhile
                Saved.load(this)?.let { if (it.id == pc.id && it.hosts.firstOrNull() != host) Saved.save(this, it.answeredAt(host)) }
                c.auth(pc.id, pc.token)
            } catch (_: Exception) {
                main.post { if (client === c) { c.close(); lost() } }
            }
        }, "kos-panel-connect").start()
    }

    private fun lost() {
        client = null
        online = false
        showNotification()
        val wait = retry.failed(atHome()) ?: return
        // inexact, and allowed while the phone sleeps: no exact-alarm permission
        getSystemService(AlarmManager::class.java).setAndAllowWhileIdle(AlarmManager.ELAPSED_REALTIME_WAKEUP, SystemClock.elapsedRealtime() + wait, retryIntent())
    }

    private fun retryIntent() = pending(RETRY, 1)

    /** The PC's panel is off, or it no longer knows this phone: nothing runs until the app hears otherwise from it. */
    private fun pcOff() {
        PanelChoice.setPcOff(this, true)
        stopSelf()
    }

    private inner class Events : KosClient.Listener {
        var owner: KosClient? = null
        private fun mine(work: () -> Unit) { main.post { if (client === owner) work() } }

        override fun onPcInfo(info: PcInfo) = mine {
            if (!info.panel) { pcOff(); return@mine } // also a PC too old to know the panel
            online = true
            retry.changed()
            PanelChoice.addHome(this@PhonePanelService, lans.keys())
            mirror.reset()
            showNotification()
            changed()
        }

        override fun onPanel(on: Boolean) = mine { if (!on) pcOff() }

        /** Once a minute: also when what was paused stops counting as playing, and the time to full moves on. */
        override fun onPing() { awake(); mine { changed() } }

        override fun onAsk(ask: PanelAsk) { awake(); mine { answer(ask) } }

        override fun onEnded(how: Ended, error: String?) = mine { if (how == Ended.Refused) pcOff() else if (how != Ended.Closed) lost() }
    }

    /** Awake long enough to read and send a few lines (the phone may have been asleep). */
    private fun awake() = wake.acquire(5_000)

    // ---------- what is shown ----------
    /** Something may have changed (any thread): gathered for a moment, then only the difference is sent. */
    fun changed() {
        main.post {
            if (!online || gathering) return@post
            gathering = true
            awake()
            main.postDelayed({ send(FIRST_LINES) }, GATHER_MS)
        }
    }

    private fun send(max: Int) {
        val c = client
        if (!online || c == null) { gathering = false; return }
        try {
            sender.execute {
                mirror.status(status())
                KosNotifications.current?.let { mirror.notes(it.notes()); mirror.media(it.media()) } ?: run { mirror.notes(emptyList()); mirror.media(PanelMedia.NONE) }
                val lines = mirror.take(max)
                try { lines.forEach(c::line) } catch (_: Exception) { } // the reading thread reports the dropped connection
                main.post {
                    if (lines.size < max - 1) gathering = false
                    else { awake(); main.postDelayed({ send(MORE_LINES) }, MORE_MS) } // more waits: at the pace the PC takes
                }
            }
        } catch (_: RejectedExecutionException) { } // the service is ending
    }

    private fun status(): PanelStatus {
        val b = ContextCompat.registerReceiver(this, null, IntentFilter(Intent.ACTION_BATTERY_CHANGED), ContextCompat.RECEIVER_NOT_EXPORTED)
        val level = b?.getIntExtra(BatteryManager.EXTRA_LEVEL, 0) ?: 0
        val scale = (b?.getIntExtra(BatteryManager.EXTRA_SCALE, 100) ?: 100).coerceAtLeast(1)
        val charging = b?.getIntExtra(BatteryManager.EXTRA_STATUS, -1) == BatteryManager.BATTERY_STATUS_CHARGING
        val full = if (charging && Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) getSystemService(BatteryManager::class.java).computeChargeTimeRemaining() else -1
        return PanelStatus(level * 100 / scale, charging, if (full > 0) ((full + 30_000) / 60_000).toInt().coerceIn(1, 6000) else -1, dnd(), ringer.ringing, KosNotifications.current != null)
    }

    private fun dnd(): Int {
        val m = getSystemService(NotificationManager::class.java)
        if (!m.isNotificationPolicyAccessGranted) return -1
        return if (m.currentInterruptionFilter == NotificationManager.INTERRUPTION_FILTER_ALL || m.currentInterruptionFilter == NotificationManager.INTERRUPTION_FILTER_UNKNOWN) 0 else 1
    }

    // ---------- what the PC asks ----------
    private fun answer(ask: PanelAsk) {
        val listener = KosNotifications.current
        val c = client ?: return
        fun done(ok: Boolean) { try { sender.execute { try { c.line(ask.done(ok)) } catch (_: Exception) { } } } catch (_: RejectedExecutionException) { }; changed() } // dropped, or ending
        when (ask.what) {
            "l-ring" -> done(if (ask.on) ringer.start() else { ringer.stop(); true })
            "l-dnd" -> {
                val m = getSystemService(NotificationManager::class.java)
                if (!m.isNotificationPolicyAccessGranted) { done(false); return }
                m.setInterruptionFilter(if (ask.on) NotificationManager.INTERRUPTION_FILTER_PRIORITY else NotificationManager.INTERRUPTION_FILTER_ALL)
                // read back: from Android 15 an app turns off only what it turned on, not what the person did
                main.postDelayed({ done((dnd() == 1) == ask.on) }, 400)
            }
            "l-dismiss" -> done(listener?.dismiss(ask.id) == true)
            "l-clear" -> done(listener?.clear() == true)
            "l-reply" -> done(listener?.reply(ask.id, ask.text) == true)
            "l-media" -> done(listener?.mediaKey(ask.key) == true)
        }
    }

    // ---------- the notification ----------
    private fun pending(action: String, code: Int) =
        PendingIntent.getService(this, code, Intent(this, PhonePanelService::class.java).setAction(action), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)

    private fun action(text: Int, action: String, code: Int) = Notification.Action.Builder(null, getString(text), pending(action, code)).build()

    private fun open() = PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)

    private fun notification(): Notification {
        val m = getSystemService(NotificationManager::class.java)
        m.createNotificationChannel(NotificationChannel(CHANNEL, getString(R.string.panel_title), NotificationManager.IMPORTANCE_LOW).apply { setShowBadge(false) })
        return Notification.Builder(this, CHANNEL).setSmallIcon(android.R.drawable.stat_sys_data_bluetooth).setContentTitle(getString(R.string.panel_note_title))
            .setContentText(getString(if (online) R.string.panel_note_online else R.string.panel_note_waiting)).setOngoing(true).setContentIntent(open())
            .addAction(action(R.string.panel_turn_off, OFF, 2)).build()
    }

    private fun showNotification() {
        val m = getSystemService(NotificationManager::class.java)
        m.notify(NOTE, notification())
        if (!ringer.ringing) { m.cancel(RING_NOTE); return }
        // on top of the screen, with Stop; silent: the ringing is the sound
        m.createNotificationChannel(NotificationChannel(RING_CHANNEL, getString(R.string.panel_ring_channel), NotificationManager.IMPORTANCE_HIGH).apply { setSound(null, null) })
        m.notify(RING_NOTE, Notification.Builder(this, RING_CHANNEL).setSmallIcon(android.R.drawable.ic_lock_silent_mode_off).setContentTitle(getString(R.string.panel_ring_title))
            .setCategory(Notification.CATEGORY_ALARM).setVisibility(Notification.VISIBILITY_PUBLIC).setContentIntent(open()).addAction(action(R.string.panel_ring_stop, STOP_RING, 3)).build())
    }

    fun ringing() = ringer.ringing
    fun stopRinging() = ringer.stop()

    companion object {
        private const val NOTE = 1
        private const val RING_NOTE = 2
        private const val CHANNEL = "panel"
        private const val RING_CHANNEL = "find"
        private const val OFF = "org.thekos.phone.PANEL_OFF"
        private const val STOP_RING = "org.thekos.phone.STOP_RING"
        private const val RETRY = "org.thekos.phone.PANEL_RETRY"
        private const val IN_FRONT = "front"
        private const val GATHER_MS = 400L
        /** Within what the PC takes: a burst of 200 lines, then 20 a second. */
        private const val FIRST_LINES = 110
        private const val MORE_LINES = 10
        private const val MORE_MS = 700L

        @Volatile var running: PhonePanelService? = null; private set

        /** From the open app (or after a restart of the phone, [front] false). */
        fun start(context: Context, front: Boolean = true) =
            try { context.startForegroundService(Intent(context, PhonePanelService::class.java).putExtra(IN_FRONT, front)); Unit } catch (_: IllegalStateException) { } // Android doesn't allow it now: when the app opens

        fun stop(context: Context) { context.stopService(Intent(context, PhonePanelService::class.java)) }
    }
}

/** After a restart of the phone, or an update of the app: the panel's connection comes back if it was on. */
class PanelStart : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        if (intent.action != Intent.ACTION_BOOT_COMPLETED && intent.action != Intent.ACTION_MY_PACKAGE_REPLACED) return
        if (PanelChoice.on(context) && !PanelChoice.pcOff(context)) PhonePanelService.start(context, front = false)
    }
}

/**
 * "Find": the alarm sound at the alarm stream's full volume, heard on silent and through Do Not Disturb as an alarm is, at most a minute;
 * then the volume goes back to what it was. Main thread.
 */
class Ringer(private val context: Context, private val changed: () -> Unit) {
    private val audio = context.getSystemService(AudioManager::class.java)
    private val notifications = context.getSystemService(NotificationManager::class.java)
    private val main = Handler(Looper.getMainLooper())
    private var player: MediaPlayer? = null
    private var filter = -1
    private val end = Runnable { stop() }
    val ringing get() = player != null

    init { restore() } // killed while it rang

    fun start(): Boolean {
        if (player != null) return true
        val sound = RingtoneManager.getActualDefaultRingtoneUri(context, RingtoneManager.TYPE_ALARM) ?: RingtoneManager.getActualDefaultRingtoneUri(context, RingtoneManager.TYPE_RINGTONE)
            ?: RingtoneManager.getDefaultUri(RingtoneManager.TYPE_ALARM)
        val p = MediaPlayer()
        try {
            PanelChoice.setVolume(context, audio.getStreamVolume(AudioManager.STREAM_ALARM)) // saved first
            // Before Android 15 "total silence" (or a Do Not Disturb without alarms) can be opened for alarms; from 15 an app can't loosen it.
            if (Build.VERSION.SDK_INT < Build.VERSION_CODES.VANILLA_ICE_CREAM && notifications.isNotificationPolicyAccessGranted
                && notifications.currentInterruptionFilter in setOf(NotificationManager.INTERRUPTION_FILTER_NONE, NotificationManager.INTERRUPTION_FILTER_PRIORITY)) {
                filter = notifications.currentInterruptionFilter
                notifications.setInterruptionFilter(NotificationManager.INTERRUPTION_FILTER_ALARMS)
            }
            audio.setStreamVolume(AudioManager.STREAM_ALARM, audio.getStreamMaxVolume(AudioManager.STREAM_ALARM), 0)
            p.setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_ALARM).setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION).build())
            p.setWakeMode(context, PowerManager.PARTIAL_WAKE_LOCK)
            p.setDataSource(context, sound)
            p.isLooping = true
            p.prepare()
            p.start()
        } catch (_: Exception) { // no sound set, or Android refused the volume
            p.release()
            restore()
            return false
        }
        player = p
        main.postDelayed(end, MAX_MS)
        changed()
        return true
    }

    fun stop() {
        val p = player ?: return
        player = null
        main.removeCallbacks(end)
        p.release()
        restore()
        changed()
    }

    private fun restore() {
        val before = PanelChoice.volume(context)
        if (before >= 0) try { audio.setStreamVolume(AudioManager.STREAM_ALARM, before, 0) } catch (_: SecurityException) { } // refused in total silence: left as it is
        PanelChoice.setVolume(context, -1)
        if (filter >= 0 && notifications.isNotificationPolicyAccessGranted) notifications.setInterruptionFilter(filter)
        filter = -1
    }

    companion object { const val MAX_MS = 60_000L }
}
