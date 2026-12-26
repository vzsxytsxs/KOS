package org.thekos.phone

import org.json.JSONArray
import org.json.JSONObject

/** The limits of the PC's side (PhoneLinkState): a longer text would close the connection, so it is cut here. */
object PanelLimits {
    const val NOTES = 50
    const val APP = 40
    const val TITLE = 100
    const val TEXT = 1000
    const val ICON_BYTES = 8 * 1024
    const val REPLY = 500

    /** At most [max] UTF-16 units, never half of a pair, no NUL. */
    fun cut(text: CharSequence?, max: Int): String {
        val t = (text ?: "").toString().replace("\u0000", "").trim()
        if (t.length <= max) return t
        return t.substring(0, if (t[max - 1].isHighSurrogate()) max - 1 else max)
    }

    /** The id the PC knows a notification (or an app's icon) by: the phone's own key never leaves it. */
    fun id(key: String) = PinnedTrust.sha256Hex(key.toByteArray()).take(16).lowercase()
}

/** A notification as the PC shows it. */
data class PanelNote(val id: String, val app: String, val icon: String, val title: String, val text: String, val time: Long, val clear: Boolean, val reply: Boolean)

/** What decides whether a notification is shown on the PC. */
data class NoteFacts(
    val own: Boolean, val ongoing: Boolean, val foregroundService: Boolean, val groupSummary: Boolean, val group: String?, val media: Boolean, val empty: Boolean,
)

object PanelFilter {
    /**
     * Left out: KOS's own, a running service's, what plays and who calls (they have their own places), an empty one, and a group's summary when the group's own
     * notifications are there too ([groups]: those of the notifications that aren't summaries).
     */
    fun shows(n: NoteFacts, groups: Set<String?>) =
        !n.own && !n.ongoing && !n.foregroundService && !n.media && !n.empty && !(n.groupSummary && n.group in groups)
}

data class PanelStatus(val battery: Int, val charging: Boolean, val fullMin: Int, val dnd: Int, val ring: Boolean, val notes: Boolean,
    /** The parts turned on here ([PanelItem]); told only when there are any: a PC of protocol version 4 never hears of them. */
    val can: List<String> = emptyList()) {
    fun line() = JSONObject().put("t", "l-status").put("battery", battery.coerceIn(0, 100)).put("charging", charging).put("fullMin", fullMin.coerceIn(-1, 6000))
        .put("dnd", dnd.coerceIn(-1, 1)).put("ring", ring).put("notes", notes).also { if (can.isNotEmpty()) it.put("can", JSONArray(can)) }

    companion object {
        /** Longer than any phone takes: some makers' Android answers with a number that isn't the milliseconds it should be. */
        private const val MAX_FULL_MIN = 12 * 60L

        /** Android's time to full (ms) in minutes; -1, not shown, when it doesn't know or the number can't be true. */
        fun fullMin(ms: Long): Int = if (ms <= 0 || ms > MAX_FULL_MIN * 60_000) -1 else ((ms + 30_000) / 60_000).toInt().coerceAtLeast(1)
    }
}

data class PanelMedia(val title: String, val artist: String, val playing: Boolean, val next: Boolean) {
    fun line() = JSONObject().put("t", "l-media").put("title", PanelLimits.cut(title, PanelLimits.TITLE)).put("artist", PanelLimits.cut(artist, PanelLimits.TITLE))
        .put("playing", playing).put("next", next)

    companion object { val NONE = PanelMedia("", "", playing = false, next = false) }
}

/** Someone is calling: who, and what may be done from the PC. */
data class PanelCall(val id: String, val name: String, val decline: Boolean, val silence: Boolean, val silenced: Boolean) {
    fun line() = JSONObject().put("t", "l-call").put("id", id).put("title", PanelLimits.cut(name, PanelLimits.TITLE)).put("decline", decline).put("silence", silence).put("silenced", silenced)

    companion object { val NONE = PanelCall("", "", decline = false, silence = false, silenced = false) }
}

/** Whether a calling app's notification is of a call that rings now. [type]: Notification.CallStyle's own (Android 12), 0 when it isn't one. */
fun rings(call: Boolean, type: Int, fullScreen: Boolean) = call && when (type) {
    1 -> true // incoming
    0 -> fullScreen // an older way: the screen it opens over the lock; a call under way has none
    else -> false
}

/** The ringer silenced from the PC for one call. A phone that is on silent or vibrate already is never touched; [saved] outlives the app. */
class Hush(private val saved: () -> Boolean, private val save: (Boolean) -> Unit, private val normal: () -> Boolean, private val mute: (Boolean) -> Boolean) {
    val quiet get() = saved() || !normal()

    @Synchronized fun on(): Boolean {
        if (quiet) return true
        save(true) // first: killed in between, it is still put back
        return mute(true).also { if (!it) save(false) }
    }

    /** The call is over, or nobody can tell any more. */
    @Synchronized fun over() { if (saved()) { mute(false); save(false) } }
}

/**
 * What the PC was told and what is true now: [take] gives the lines that make up the difference, and nothing when nothing changed. Kept in
 * memory only. Pure (tested on the JVM).
 */
class PanelMirror(private val small: (String) -> String? = { null }, private val icon: (String) -> String?) {
    private var photos: List<String> = emptyList()
    private var toldPhotos: List<String> = emptyList()
    private var call = PanelCall.NONE
    private var toldCall = PanelCall.NONE
    private val now = LinkedHashMap<String, PanelNote>()
    private val told = LinkedHashMap<String, PanelNote>()
    private val icons = HashSet<String>()
    private var status: PanelStatus? = null
    private var toldStatus: PanelStatus? = null
    private var media = PanelMedia.NONE
    private var toldMedia = PanelMedia.NONE

    /** A new connection: the PC knows nothing. */
    @Synchronized fun reset() { told.clear(); icons.clear(); toldStatus = null; toldMedia = PanelMedia.NONE; toldPhotos = emptyList(); toldCall = PanelCall.NONE }

    @Synchronized fun notes(all: List<PanelNote>) { now.clear(); all.sortedByDescending { it.time }.take(PanelLimits.NOTES).forEach { now[it.id] = it } }
    @Synchronized fun status(s: PanelStatus) { status = s }
    @Synchronized fun media(m: PanelMedia) { media = m }
    @Synchronized fun photos(ids: List<String>) { photos = ids.take(4) }
    @Synchronized fun call(c: PanelCall) { call = c }

    /** At most [max] lines, the state first; the rest at the next call. */
    @Synchronized fun take(max: Int): List<JSONObject> = buildList {
        val s = status ?: return@buildList
        if (s != toldStatus) {
            add(s.line())
            // told that it may not read them, the PC forgets what it had
            if (!s.notes) { told.clear(); icons.clear(); toldMedia = PanelMedia.NONE }
            // so with what was turned off
            if (PanelItem.PHOTOS !in s.can) toldPhotos = emptyList()
            if (PanelItem.CALLS !in s.can) toldCall = PanelCall.NONE
            toldStatus = s
        }
        if (PanelItem.CALLS in s.can && call != toldCall) { add(call.line()); toldCall = call }
        if (PanelItem.PHOTOS in s.can && photos != toldPhotos && size + 5 <= max) {
            add(JSONObject().put("t", "l-photos").put("ids", JSONArray(photos)))
            for (id in photos) if (id !in toldPhotos) small(id)?.let { add(JSONObject().put("t", "l-photo").put("id", id).put("image", it)) }
            toldPhotos = photos
        }
        if (!s.notes) return@buildList
        if (media != toldMedia && size < max) { add(media.line()); toldMedia = media }
        for (id in told.keys.filter { it !in now }) {
            if (size >= max) return@buildList
            add(JSONObject().put("t", "l-gone").put("id", id))
            told.remove(id)
        }
        for (n in now.values) {
            if (told[n.id] == n) continue
            if (size + 2 > max) return@buildList
            if (n.icon.isNotEmpty() && icons.add(n.icon)) icon(n.icon)?.let { add(JSONObject().put("t", "l-icon").put("id", n.icon).put("image", it)) }
            add(line(n))
            told[n.id] = n
        }
    }

    companion object {
        fun line(n: PanelNote) = JSONObject().put("t", "l-note").put("id", n.id).put("app", PanelLimits.cut(n.app, PanelLimits.APP)).put("icon", n.icon)
            .put("title", PanelLimits.cut(n.title, PanelLimits.TITLE)).put("text", PanelLimits.cut(n.text, PanelLimits.TEXT)).put("when", maxOf(0L, n.time))
            .put("clear", n.clear).put("reply", n.reply)
    }
}

/**
 * When the background connection is tried again. At once on another network; on a network where the PC answered before, after 15 s, 30 s,
 * 1, 2, 5 and then every 15 minutes (the PC may be off); anywhere else never again until the network changes. Only a try on a known network
 * may search it ([search]): a café's is never scanned from the background. Pure (tested on the JVM).
 */
class PanelRetry {
    private var tries = 0

    fun changed() { tries = 0 }

    fun search(known: Boolean) = known && (tries == 0 || tries >= WAITS.size)

    /** A try failed or the connection dropped: the wait in ms, or null: only another network (or the app opened) brings the next. */
    fun failed(known: Boolean): Long? {
        if (!known) return null
        return WAITS[minOf(tries, WAITS.size - 1)].also { tries++ }
    }

    companion object { val WAITS = longArrayOf(15_000, 30_000, 60_000, 120_000, 300_000, 900_000) }
}

/** Whether anything of the panel runs on the phone: chosen here, and not said to be off by the PC. Pure (tested on the JVM). */
data class PanelGate(val on: Boolean = false, val pcOff: Boolean = false) {
    val runs get() = on && !pcOff

    /** Chosen in the app or in the fixed notification. A PC that had said "off" is asked again. */
    fun chosen(on: Boolean) = PanelGate(on, false)
    /** What the PC said: to the open app, or by closing the background connection (a PC too old to know the panel says "off"). */
    fun pcSays(panel: Boolean) = if (on) copy(pcOff = !panel) else this
}

/** A request of the PC's panel ([n] is answered with "l-done"). */
data class PanelAsk(val n: Int, val what: String, val on: Boolean, val id: String, val text: String, val key: String) {
    fun done(ok: Boolean) = JSONObject().put("t", "l-done").put("n", n).put("ok", ok)

    companion object {
        private val idRe = Regex("^[0-9a-f]{16}$")
        private val WHAT = setOf("l-ring", "l-dnd", "l-dismiss", "l-clear", "l-reply", "l-media", "l-clip", "l-call", "l-get")
        const val CLIP = 20_000

        /** The closed list of what the PC may ask; null for anything else. */
        fun parse(m: JSONObject): PanelAsk? {
            val what = m.optString("t").takeIf { it in WHAT } ?: return null
            val n = (m.opt("n") as? Int)?.takeIf { it >= 0 } ?: return null // without a number it could never be answered
            val a = PanelAsk(n, what, m.optBoolean("on"), m.optString("id"), m.optString("text"), m.optString("key"))
            return when (what) {
                "l-ring", "l-dnd" -> a.takeIf { m.opt("on") is Boolean }
                "l-dismiss" -> a.takeIf { idRe.matches(a.id) }
                "l-reply" -> a.takeIf { idRe.matches(a.id) && a.text.isNotBlank() && a.text.length <= PanelLimits.REPLY }
                "l-clip" -> a.takeIf { a.text.isNotEmpty() && a.text.length <= CLIP }
                "l-call" -> a.takeIf { idRe.matches(a.id) && (a.key == "silence" || a.key == "decline") }
                "l-get" -> a.takeIf { idRe.matches(a.id) }
                "l-media" -> a.takeIf { a.key == "playpause" || a.key == "next" }
                else -> a
            }
        }
    }
}
