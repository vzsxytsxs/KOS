package org.thekos.phone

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
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicBoolean

/** How a shortcut's tap ended; what it says ([Quick.text]). */
enum class QuickEnd { None, NoAnswer, Removed, Refused, NotConfirmed, WakeSent, WakeNotSent }

/** [gamemode] is what the PC said, never what was asked for (null: it said nothing); [host] is where it answered. */
data class QuickResult(val end: QuickEnd, val gamemode: Boolean? = null, val host: String? = null)

/**
 * The Quick Settings tiles and the home screen widget: a tap opens one short connection to the paired PC (same pinned certificate, token
 * and lines as the app), acts, reads the state back and closes. Nothing runs between taps, so what they show is the last reading, with its time.
 */
object Quick {
    private const val FILE = "quick"
    const val DEADLINE_MS = 25_000L
    private val busy = AtomicBoolean(false)
    @Volatile var working: String? = null; private set
    private val main by lazy { Handler(Looper.getMainLooper()) } // not on the JVM, where the tests run setGamemode
    private fun prefs(c: Context) = c.getSharedPreferences(FILE, Context.MODE_PRIVATE)

    /** The last thing the PC said about gamemode (null: nothing yet), and when. */
    fun gamemode(c: Context): Boolean? = prefs(c).let { if (it.contains("on")) it.getBoolean("on", false) else null }
    fun readAt(c: Context) = prefs(c).getLong("at", 0)
    private fun end(c: Context, action: String): QuickEnd = QuickEnd.entries.firstOrNull { it.name == prefs(c).getString("end-$action", null) } ?: QuickEnd.None

    /** The PC said its state (a shortcut's connection, or the open app's). */
    fun saw(c: Context, on: Boolean) {
        prefs(c).edit().putBoolean("on", on).putLong("at", System.currentTimeMillis()).remove("end-$GAMEMODE").remove("end-$WAKE").apply()
        refresh(c)
    }

    fun forget(c: Context) { prefs(c).edit().clear().apply(); refresh(c) }

    /** The tap's own text: under way, how the last one ended, or why there is nothing to do; null when there is nothing to say. */
    fun text(c: Context, action: String): String? {
        val r = Language.wrap(c).res()
        val pc = Saved.load(c)
        return when {
            pc == null -> r.s(R.string.quick_not_paired)
            action == WAKE && pc.mac.isEmpty() -> r.s(R.string.quick_no_mac)
            working == action -> r.s(R.string.link_connecting)
            else -> text(r, end(c, action))
        }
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

    /** Does [action], then [done]. One at a time: a second tap meanwhile does nothing. Off the main thread, over in half a minute at most. */
    fun run(c: Context, action: String, done: () -> Unit) {
        val pc = Saved.load(c)
        if (pc == null || !can(c, action) || !busy.compareAndSet(false, true)) { refresh(c); done(); return }
        working = action
        refresh(c)
        Thread({
            try {
                val result = if (action == WAKE) QuickResult(if (WakeOnLan.send(pc)) QuickEnd.WakeSent else QuickEnd.WakeNotSent)
                    else { val lans = Lans(c) {}; setGamemode(pc, gamemode(c) != true, { lans.places() }) }
                // the app may have forgotten this PC, or paired another, meanwhile
                val now = Saved.load(c)
                if (now?.id == pc.id) {
                    if (result.host != null && now.hosts.firstOrNull() != result.host) Saved.save(c, now.answeredAt(result.host))
                    result.gamemode?.let { saw(c, it) }
                    prefs(c).edit().putString("end-$action", result.end.name).apply()
                }
            } finally {
                working = null
                busy.set(false)
                refresh(c)
                // before Android 10 a tile has no second line of its own
                if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) text(c, action)?.let { t -> main.post { Toast.makeText(c, t, Toast.LENGTH_LONG).show() } }
                done()
            }
        }, "kos-quick").start()
    }

    /** Gamemode [on] (not a flip: two taps can't cancel each other), answered only with what the PC's state said after it. Blocking. */
    fun setGamemode(pc: SavedPc, on: Boolean, places: () -> List<Place>, deadlineMs: Long = DEADLINE_MS): QuickResult {
        val heard = LinkedBlockingQueue<Any>()
        val client = KosClient(pc.fingerprint, object : KosClient.Listener {
            override fun onState(state: PcState) { heard.add(state.gamemode) }
            override fun onReply(n: Int, what: String, ok: Boolean, error: String?, ms: Long) { if (what == "gamemode" && !ok) heard.add(QuickEnd.Refused) }
            override fun onEnded(how: Ended, error: String?) { heard.add(if (pairingEnded(how, error)) QuickEnd.Removed else if (how == Ended.Refused) QuickEnd.Refused else QuickEnd.NoAnswer) }
        })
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
}

/** A Quick Settings tile. The work runs in [KosWidget], a receiver: Android may unbind the tile as soon as the shade closes. */
abstract class KosTile(private val action: String) : TileService() {
    override fun onStartListening() { shown.add(this); show() }
    override fun onStopListening() { shown.remove(this) }
    override fun onDestroy() { shown.remove(this); super.onDestroy() }

    /** On a locked phone it asks to unlock first: whoever picks it up can't turn the PC on. */
    override fun onClick() {
        val tap = Runnable { sendBroadcast(Intent(this, KosWidget::class.java).setAction(action)) }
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
        val pending = goAsync()
        Quick.run(context.applicationContext, action) { pending.finish() }
    }

    override fun onUpdate(context: Context, manager: AppWidgetManager, ids: IntArray) = manager.updateAppWidget(ids, views(context))

    companion object {
        /** "On · 14:32": the last reading and its time (with the day when it isn't today's); "No reading yet". */
        fun state(c: Context): String {
            val on = Quick.gamemode(c) ?: return Language.wrap(c).getString(R.string.quick_never)
            val at = Quick.readAt(c)
            val time = DateUtils.formatDateTime(Language.wrap(c), at, DateUtils.FORMAT_SHOW_TIME or if (DateUtils.isToday(at)) 0 else DateUtils.FORMAT_SHOW_DATE or DateUtils.FORMAT_NUMERIC_DATE)
            return Language.wrap(c).getString(if (on) R.string.quick_on_at else R.string.quick_off_at, time)
        }

        fun views(c: Context): RemoteViews {
            val r = Language.wrap(c).res()
            val pc = Saved.load(c)
            return RemoteViews(c.packageName, R.layout.kos_widget).apply {
                setTextViewText(R.id.pc, pc?.name ?: r.s(R.string.app_name))
                setTextViewText(R.id.state, if (pc == null) r.s(R.string.quick_not_paired) else r.s(R.string.quick_gamemode, state(c)))
                // the note: what the last tap did when it needs saying, else when this is read again
                setTextViewText(R.id.note, if (pc == null) "" else Quick.text(c, Quick.GAMEMODE) ?: (if (pc.mac.isEmpty()) null else Quick.text(c, Quick.WAKE)) ?: r.s(R.string.quick_widget_when))
                setTextViewText(R.id.gamemode, r.s(R.string.tab_gamemode))
                setTextViewText(R.id.wake, r.s(R.string.wake_button))
                setTextColor(R.id.gamemode, (if (Quick.gamemode(c) == true) Kos.Go else Kos.Text).toArgb())
                for ((id, action) in listOf(R.id.gamemode to Quick.GAMEMODE, R.id.wake to Quick.WAKE)) {
                    setViewVisibility(id, if (Quick.can(c, action)) android.view.View.VISIBLE else android.view.View.GONE)
                    setOnClickPendingIntent(id, PendingIntent.getBroadcast(c, 0, Intent(c, KosWidget::class.java).setAction(action), PendingIntent.FLAG_IMMUTABLE))
                }
                setOnClickPendingIntent(R.id.root, PendingIntent.getActivity(c, 0, Intent(c, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE))
            }
        }
    }
}
