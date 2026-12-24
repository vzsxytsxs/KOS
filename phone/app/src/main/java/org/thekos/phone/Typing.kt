package org.thekos.phone

/**
 * Typing into a text field of KOS couch mode on the PC (protocol version 3): each "type" line carries the field's whole text, which the PC
 * takes only within its limits (a line outside them is unknown-action and the connection is closed), so the phone cleans it first.
 */
object Typing {
    /** UTF-16 units, as the PC counts them. */
    const val MAX = 200

    /**
     * [text] as the PC takes it: no control characters (C0, DEL, C1: no tab, no newline), no line or paragraph separator, no lone
     * surrogate, and cut at [MAX] without splitting a surrogate pair (an emoji is dropped whole, never cut in half).
     */
    fun clean(text: String): String {
        val out = StringBuilder(minOf(text.length, MAX))
        var i = 0
        while (i < text.length) {
            val c = text[i]
            if (c.isHighSurrogate() && i + 1 < text.length && text[i + 1].isLowSurrogate()) {
                if (out.length + 2 > MAX) break
                out.append(c).append(text[i + 1])
                i += 2
                continue
            }
            i++
            if (c.isISOControl() || c.isSurrogate() || c.code == 0x2028 || c.code == 0x2029) continue
            if (out.length + 1 > MAX) break
            out.append(c)
        }
        return out.toString()
    }
}

/**
 * At most one "type" line every [gapMs] while the person types: the first change goes at once, later ones within the gap are held and only
 * the latest goes when the gap is over. Enter goes at once with the latest text and drops what was held. Times come from the caller.
 */
class TypePacer(private val gapMs: Long = 100) {
    private var lastAt = Long.MIN_VALUE / 2
    private var sent: String? = null
    /** The text held for the next turn (null: none). */
    var pending: String? = null; private set

    /** The field's text changed at [now]: the text to send now, or null (held: call [due] after [waitMs], or nothing new). */
    fun change(text: String, now: Long): String? {
        if (text == sent) { pending = null; return null }
        if (now - lastAt >= gapMs) return mark(text, now)
        pending = text
        return null
    }

    /** How long until the held text may go. */
    fun waitMs(now: Long): Long = maxOf(0L, lastAt + gapMs - now)

    /** The held text, when its turn has come. */
    fun due(now: Long): String? {
        val p = pending ?: return null
        return if (now - lastAt >= gapMs) mark(p, now) else null
    }

    /** Enter: always sent at once, with [text]. */
    fun enter(text: String, now: Long): String = mark(text, now)

    /** The field closed: the next one starts empty. */
    fun reset() { lastAt = Long.MIN_VALUE / 2; sent = null; pending = null }

    private fun mark(text: String, now: Long): String { sent = text; lastAt = now; pending = null; return text }
}
