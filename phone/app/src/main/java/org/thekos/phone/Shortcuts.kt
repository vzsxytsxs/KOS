package org.thekos.phone

import android.app.KeyguardManager
import android.app.PendingIntent
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProvider
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.graphics.drawable.Icon
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.service.quicksettings.Tile
import android.service.quicksettings.TileService
import android.text.format.DateUtils
import android.widget.RemoteViews
import android.widget.Toast
import androidx.compose.ui.graphics.toArgb
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit

/** How a shortcut's tap ended; what it says ([Quick.text]). */
enum class QuickEnd { None, NoAnswer, Removed, Refused, NotConfirmed, WakeSent, WakeNotSent }

/** The last tap of a tile or of the widget: which, how it ended and when. */
data class LastTap(val action: String, val end: QuickEnd, val at: Long)

/** [gamemode] is what the PC said, never what was asked for (null: it said nothing); [host] is where it answered. */
data class QuickResult(val end: QuickEnd, val gamemode: Boolean? = null, val host: String? = null)

/**
 * The Quick Settings tiles and the home screen widget: a tap opens one short connection to the paired PC (same pinned certificate, token
 * and lines as the app), acts, reads the state back and closes. Nothing runs between taps, so what they show is the last reading, with its time.
 */
object Quick {
    private const val FILE = "quick"
    const val DEADLINE_MS = 25_000L
    /** How long the end of a tap is still worth saying. */
    const val SAID_MS = 10 * 60_000L
    /** The actions under way: one of each at a time. */
    private val working: MutableSet<String> = ConcurrentHashMap.newKeySet()
    /** Other KOS PCs met while looking for this one, left alone between taps too. */
    private val strangers = Strangers()
    private val main by lazy { Handler(Looper.getMainLooper()) } // not on the JVM, where the tests run setGamemode
    private fun prefs(c: Context) = c.getSharedPreferences(FILE, Context.MODE_PRIVATE)

    /** The last thing the PC said about gamemode (null: nothing yet), and when. */
    fun gamemode(c: Context): Boolean? = prefs(c).let { if (it.contains("on")) it.getBoolean("on", false) else null }
    fun readAt(c: Context) = prefs(c).getLong("at", 0)
    private fun last(c: Context): LastTap? = prefs(c).let { p ->
        QuickEnd.entries.firstOrNull { it.name == p.getString("end", null) }?.let { LastTap(p.getString("tap", "")!!, it, p.getLong("tapAt", 0)) }
    }

    /** The PC said its state (a shortcut's connection, or the open app's): what a tap before that said is over. */
    fun saw(c: Context, on: Boolean) {
        prefs(c).edit().putBoolean("on", on).putLong("at", System.currentTimeMillis()).remove("end").apply()
        refresh(c)
    }

    fun forget(c: Context) { prefs(c).edit().clear().apply(); refresh(c) }

    /** What the tile of [action] says, or the widget (null: the last tap, whichever it was). */
    fun text(c: Context, action: String?): String? {
        val pc = Saved.load(c)
        return words(Language.wrap(c).res(), pc != null, pc?.mac?.isNotEmpty() == true, working, last(c), action, System.currentTimeMillis()) { KosWidget.time(c, it) }
    }

    /** Under way, how the last tap ended and when, or why there is nothing to do; null when there is nothing to say. Only the last tap speaks: an older one's
     *  failure never covers it. */
    fun words(r: Res, paired: Boolean, mac: Boolean, working: Set<String>, last: LastTap?, action: String?, now: Long, time: (Long) -> String): String? = when {
        !paired -> r.s(R.string.quick_not_paired)
        action == WAKE && !mac -> r.s(R.string.quick_no_mac)
        (action == null && working.isNotEmpty()) || action in working -> r.s(R.string.link_connecting)
        last == null || action != null && last.action != action || now - last.at !in 0..SAID_MS -> null
        else -> text(r, last.end)?.let { "$it · ${time(last.at)}" }
    }

    fun text(r: Res, end: QuickEnd): String? = when (end) {
        QuickEnd.None -> null
        QuickEnd.NoAnswer -> r.s(R.string.quick_no_answer)
        QuickEnd.Removed -> r.s(R.string.quick_removed)
        QuickEnd.Refused -> r.s(R.string.quick_refused)
        QuickEnd.NotConfirmed -> r.s(R.string.quick_not_confirmed)
        QuickEnd.WakeSent -> r.s(R.string.quick_wake_sent)
        QuickEnd.WakeNotSent -> r.s(R.string.quick_wake_not_sent)
    }

    fun can(c: Context, action: String) = Saved.load(c).let { it != null && (action != WAKE || it.mac.isNotEmpty()) }

    /** The tap of a button: what it asks for is set when the button is drawn or tapped, not when Android delivers it, so a double tap asks twice for the same. */
    fun tap(c: Context, action: String): Intent = Intent(c, KosWidget::class.java).setAction(action).putExtra(ON, gamemode(c) != true)

    /** Does [action] ([on]: gamemode's), then [done]. A second tap of the same button meanwhile does nothing. Off the main thread, over in half a minute at most. */
    fun run(c: Context, action: String, on: Boolean, done: () -> Unit) {
        val pc = Saved.load(c)
        if (pc == null || !can(c, action) || !working.add(action)) { refresh(c); done(); return }
        prefs(c).edit().putString("tap", action).remove("end").apply() // the last tap from here on, whichever ends first
        refresh(c)
        Thread({
            val result = try {
                if (action == WAKE) QuickResult(if (WakeOnLan.send(pc)) QuickEnd.WakeSent else QuickEnd.WakeNotSent)
                else { val lans = Lans(c) {}; setGamemode(pc, on, { lans.places() }, strangers = strangers) }
            } catch (_: Exception) { QuickResult(if (action == WAKE) QuickEnd.WakeNotSent else QuickEnd.NoAnswer) }
            main.post { // where the app forgets or pairs a PC too: never between its load and its save here
                working.remove(action)
                val now = Saved.load(c)
                if (now != null && now.id == pc.id && now.fingerprint == pc.fingerprint) {
                    if (result.host != null && now.hosts.firstOrNull() != result.host) Saved.save(c, now.answeredAt(result.host))
                    result.gamemode?.let { saw(c, it) }
                    if (prefs(c).getString("tap", null) == action) prefs(c).edit().putString("end", result.end.name).putLong("tapAt", System.currentTimeMillis()).apply()
                }
                refresh(c)
                // before Android 10 a tile has no second line of its own
                if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) text(c, action)?.let { Toast.makeText(c, it, Toast.LENGTH_LONG).show() }
                done()
            }
        }, "kos-quick").start()
    }

    /** Gamemode [on] (not a flip: two taps can't cancel each other), answered only with what the PC's state said after it. Blocking. */
    fun setGamemode(pc: SavedPc, on: Boolean, places: () -> List<Place>, deadlineMs: Long = DEADLINE_MS, strangers: Strangers = Strangers()): QuickResult {
        val heard = LinkedBlockingQueue<Any>()
        val client = KosClient(pc.fingerprint, object : KosClient.Listener {
            override fun onState(state: PcState) { heard.add(state.gamemode) }
            override fun onReply(n: Int, what: String, ok: Boolean, error: String?, ms: Long) { if (what == "gamemode" && !ok) heard.add(QuickEnd.Refused) }
            override fun onEnded(how: Ended, error: String?) { heard.add(if (pairingEnded(how, error)) QuickEnd.Removed else if (how == Ended.Refused) QuickEnd.Refused else QuickEnd.NoAnswer) }
        }, strangers = strangers)
        val until = System.nanoTime() + deadlineMs * 1_000_000
        val limit = java.util.Timer("kos-quick-limit", true).apply { schedule(object : java.util.TimerTask() { override fun run() = client.close() }, deadlineMs) }
        var said: Boolean? = null
        var host: String? = null
        var asked = false
        fun ended(why: QuickEnd) = QuickResult(if (asked && why == QuickEnd.NoAnswer) QuickEnd.NotConfirmed else why, said, host)
        try {
            host = client.reach(pc.hosts, pc.port, places)
            client.auth(pc.id, pc.token)
            while (true) {
                when (val h = heard.poll(maxOf(0, until - System.nanoTime()), TimeUnit.NANOSECONDS) ?: return ended(QuickEnd.NoAnswer)) {
                    is Boolean -> {
                        said = h
                        if (h == on) return QuickResult(QuickEnd.None, h, host)
                        if (!asked) { asked = true; client.gamemode(on) }
                    }
                    is QuickEnd -> return ended(h)
                }
            }
        } catch (_: Exception) {
            return ended(QuickEnd.NoAnswer)
        } finally {
            limit.cancel()
            client.close()
        }
    }

    /** The tiles on screen and the widgets show what is saved now. */
    fun refresh(c: Context) {
        main.post { KosTile.shown.toList().forEach { it.show() } }
        val m = AppWidgetManager.getInstance(c) ?: return // a device without widgets
        val ids = m.getAppWidgetIds(ComponentName(c, KosWidget::class.java))
        if (ids.isNotEmpty()) m.updateAppWidget(ids, KosWidget.views(c))
    }

    const val GAMEMODE = "org.thekos.phone.GAMEMODE"
    const val WAKE = "org.thekos.phone.WAKE"
    const val ON = "on"
}

/** A Quick Settings tile. The work runs in [KosWidget], a receiver: Android may unbind the tile as soon as the shade closes. */
abstract class KosTile(private val action: String) : TileService() {
    override fun onStartListening() { shown.add(this); show() }
    override fun onStopListening() { shown.remove(this) }
    override fun onDestroy() { shown.remove(this); super.onDestroy() }

    /** On a locked phone it asks to unlock first: whoever picks it up can't turn the PC on. */
    override fun onClick() {
        val tap = Runnable { sendBroadcast(Quick.tap(this, action)) }
        if (isLocked) unlockAndRun(tap) else tap.run()
    }

    fun show() {
        val tile = qsTile ?: return
        val c = Language.wrap(this)
        val on = action == Quick.GAMEMODE && Quick.gamemode(this) == true
        val text = Quick.text(this, action)
        tile.label = c.getString(if (action == Quick.WAKE) R.string.wake_button else R.string.tab_gamemode)
        tile.icon = Icon.createWithResource(this, if (action == Quick.WAKE) R.drawable.ic_wake else R.drawable.ic_gamemode)
        tile.state = if (!Quick.can(this, action)) Tile.STATE_UNAVAILABLE else if (on) Tile.STATE_ACTIVE else Tile.STATE_INACTIVE
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) tile.subtitle = text ?: if (action == Quick.GAMEMODE) KosWidget.state(this) else ""
        tile.contentDescription = listOfNotNull(tile.label, text).joinToString(". ")
        tile.updateTile()
    }

    companion object { val shown = mutableSetOf<KosTile>() } // main thread only
}

class GamemodeTile : KosTile(Quick.GAMEMODE)
class WakeTile : KosTile(Quick.WAKE)

/**
 * The home screen widget, and the receiver of its buttons' and the tiles' taps (not exported: only this app and Android reach it). The taps come as
 * background broadcasts on purpose: Android gives those a minute, a foreground one 10 s.
 */
class KosWidget : AppWidgetProvider() {
    override fun onReceive(context: Context, intent: Intent) {
        val action = intent.action
        if (action != Quick.GAMEMODE && action != Quick.WAKE) { super.onReceive(context, intent); return }
        // a home screen that shows widgets while the phone is locked: as the tiles, nothing until it is unlocked
        if (context.getSystemService(KeyguardManager::class.java)?.isDeviceLocked == true) return
        val pending = goAsync()
        Quick.run(context.applicationContext, action, intent.getBooleanExtra(Quick.ON, true)) { pending.finish() }
    }

    override fun onUpdate(context: Context, manager: AppWidgetManager, ids: IntArray) = manager.updateAppWidget(ids, views(context))

    companion object {
        /** "On · 14:32": the last reading and its time (with the day when it isn't today's); "No reading yet". */
        fun state(c: Context): String {
            val on = Quick.gamemode(c) ?: return Language.wrap(c).getString(R.string.quick_never)
            val at = Quick.readAt(c)
            return Language.wrap(c).getString(if (on) R.string.quick_on_at else R.string.quick_off_at, time(c, at))
        }

        fun time(c: Context, at: Long): String =
            DateUtils.formatDateTime(Language.wrap(c), at, DateUtils.FORMAT_SHOW_TIME or if (DateUtils.isToday(at)) 0 else DateUtils.FORMAT_SHOW_DATE or DateUtils.FORMAT_NUMERIC_DATE)

        fun views(c: Context): RemoteViews {
            val r = Language.wrap(c).res()
            val pc = Saved.load(c)
            return RemoteViews(c.packageName, R.layout.kos_widget).apply {
                setTextViewText(R.id.pc, pc?.name ?: r.s(R.string.app_name))
                setTextViewText(R.id.state, if (pc == null) r.s(R.string.quick_not_paired) else r.s(R.string.quick_gamemode, state(c)))
                // the note: what the last tap did when it needs saying, else when this is read again
                setTextViewText(R.id.note, if (pc == null) "" else Quick.text(c, null) ?: r.s(R.string.quick_widget_when))
                setTextViewText(R.id.gamemode, r.s(R.string.tab_gamemode))
                setTextViewText(R.id.wake, r.s(R.string.wake_button))
                setTextColor(R.id.gamemode, (if (Quick.gamemode(c) == true) Kos.Go else Kos.Text).toArgb())
                for ((id, action) in listOf(R.id.gamemode to Quick.GAMEMODE, R.id.wake to Quick.WAKE)) {
                    setViewVisibility(id, if (Quick.can(c, action)) android.view.View.VISIBLE else android.view.View.GONE)
                    setOnClickPendingIntent(id, PendingIntent.getBroadcast(c, 0, Quick.tap(c, action), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT))
                }
                setOnClickPendingIntent(R.id.root, PendingIntent.getActivity(c, 0, Intent(c, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE))
            }
        }
    }
}
