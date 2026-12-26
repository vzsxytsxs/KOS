package org.thekos.phone

import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

/** "Show on the PC" without Android: what is sent, what is left out, what the PC may ask, when it connects again. */
class PanelTest {
    private fun note(n: Int, text: String = "t$n", icon: String = "", time: Long = n.toLong()) = PanelNote(PanelLimits.id("k$n"), "Chat", icon, "title", text, time, clear = true, reply = false)
    private val status = PanelStatus(64, true, 40, 0, ring = false, notes = true)
    private fun List<JSONObject>.kinds() = map { it.getString("t") }

    @Test fun only_what_changed_is_sent() {
        val m = PanelMirror { null }
        assertTrue(m.take(100).isEmpty()) // nothing before the state is known
        m.status(status); m.notes(listOf(note(1), note(2)))
        assertEquals(listOf("l-status", "l-note", "l-note"), m.take(100).kinds())
        assertTrue(m.take(100).isEmpty())
        m.notes(listOf(note(1, "new text"), note(2)))
        assertEquals("new text", m.take(100).single().getString("text"))
        m.notes(listOf(note(2)))
        m.take(100).single().let { assertEquals("l-gone", it.getString("t")); assertEquals(PanelLimits.id("k1"), it.getString("id")) }
        m.media(PanelMedia("Song", "Band", playing = true, next = true))
        assertEquals("Song", m.take(100).single().getString("title"))
        m.media(PanelMedia.NONE)
        assertEquals("", m.take(100).single().getString("title"))
        m.status(status.copy(battery = 65))
        assertEquals(65, m.take(100).single().getInt("battery"))
        m.reset() // another connection: everything again
        assertEquals(listOf("l-status", "l-note"), m.take(100).kinds())
    }

    @Test fun a_flood_goes_in_parts_newest_first_and_at_most_fifty_are_kept() {
        val m = PanelMirror { null }
        m.status(status); m.notes((1..80).map { note(it) })
        val first = m.take(11)
        assertTrue(first.size <= 11)
        assertEquals(80L, first[1].getLong("when"))
        val all = first.toMutableList()
        while (true) { val more = m.take(11); if (more.isEmpty()) break; assertTrue(more.size <= 11); all += more }
        assertEquals(50, all.count { it.getString("t") == "l-note" })
    }

    @Test fun an_icon_goes_once_before_its_first_notification() {
        val m = PanelMirror { if (it == "bad") null else "png" }
        m.status(status); m.notes(listOf(note(1, icon = "aa"), note(2, icon = "aa"), note(3, icon = "bad")))
        assertEquals(listOf("l-status", "l-note", "l-icon", "l-note", "l-note"), m.take(100).kinds())
    }

    @Test fun without_the_access_neither_notifications_nor_music_are_sent_and_given_again_they_all_are() {
        val m = PanelMirror { null }
        m.status(status); m.notes(listOf(note(1))); m.media(PanelMedia("S", "B", playing = true, next = false)); m.take(100)
        m.status(status.copy(notes = false))
        assertEquals(listOf("l-status"), m.take(100).kinds())
        m.status(status)
        assertEquals(listOf("l-status", "l-media", "l-note"), m.take(100).kinds())
    }

    @Test fun texts_are_cut_to_what_the_PC_takes_and_the_longest_line_fits() {
        val long = "\uD83C\uDF55".repeat(2000)
        val l = PanelMirror.line(PanelNote(PanelLimits.id("k"), long, PanelLimits.id("p"), long, long, -5, clear = true, reply = true))
        assertEquals(PanelLimits.APP, l.getString("app").length)
        assertEquals(PanelLimits.TITLE, l.getString("title").length)
        assertEquals(PanelLimits.TEXT, l.getString("text").length)
        assertEquals(0, l.getLong("when"))
        assertEquals("ab", PanelLimits.cut("ab\uD83C\uDF55", 3)) // never half of a pair
        assertTrue(l.toString().toByteArray().size < 16 * 1024)
        val escaped = PanelMirror.line(PanelNote(PanelLimits.id("k"), "", "", "", "\u0001".repeat(2000), 0, clear = true, reply = true))
        assertTrue(escaped.toString().toByteArray().size < 16 * 1024)
        assertTrue(Regex("^[0-9a-f]{16}$").matches(PanelLimits.id("0|com.app|1|null|10")))
        assertNotEquals(PanelLimits.id("a"), PanelLimits.id("b"))
    }

    @Test fun a_time_to_full_that_cannot_be_true_is_not_shown() {
        assertEquals(30, PanelStatus.fullMin(1_800_000))
        assertEquals(1, PanelStatus.fullMin(1))
        assertEquals(720, PanelStatus.fullMin(12 * 3_600_000L))
        for (ms in listOf(-1L, 0L, 12 * 3_600_000L + 1, 1_800_000_000L /* a real phone gave something over 100 h for some 30 min; its number isn't known */, Long.MAX_VALUE, Long.MIN_VALUE)) assertEquals("$ms", -1, PanelStatus.fullMin(ms))
    }

    @Test fun what_is_left_out() {
        val plain = NoteFacts(own = false, ongoing = false, foregroundService = false, groupSummary = false, group = "g", media = false, empty = false)
        assertTrue(PanelFilter.shows(plain, setOf("g")))
        for (n in listOf(plain.copy(own = true), plain.copy(ongoing = true), plain.copy(foregroundService = true), plain.copy(media = true), plain.copy(empty = true), plain.copy(groupSummary = true)))
            assertFalse(n.toString(), PanelFilter.shows(n, setOf("g")))
        assertTrue(PanelFilter.shows(plain.copy(groupSummary = true), setOf("other"))) // alone in its group: it is the only one there is
    }

    @Test fun the_PC_asks_only_from_the_list() {
        fun ask(json: String) = PanelAsk.parse(JSONObject(json))
        val id = PanelLimits.id("k")
        assertEquals(PanelAsk(3, "l-reply", false, id, "at eight", ""), ask("""{"t":"l-reply","n":3,"id":"$id","text":"at eight"}"""))
        assertTrue(JSONObject("""{"t":"l-done","n":3,"ok":true}""").sameJson(ask("""{"t":"l-ring","n":3,"on":true}""")!!.done(true)))
        for (bad in listOf("""{"t":"l-ring","on":true}""", """{"t":"l-clear"}""", """{"t":"l-clear","n":"1"}""", """{"t":"l-clear","n":-1}""", """{"t":"l-ring","n":1}""", """{"t":"l-ring","n":1,"on":"yes"}""", """{"t":"l-dismiss","n":1,"id":"../x"}""", """{"t":"l-reply","n":1,"id":"$id","text":" "}""",
            """{"t":"l-reply","n":1,"id":"$id","text":"${"x".repeat(501)}"}""", """{"t":"l-media","n":1,"key":"stop"}""", """{"t":"l-install","n":1}""", """{"t":"state"}""")) assertNull(bad, ask(bad))
    }

    @Test fun it_runs_only_when_both_sides_want_it() {
        assertFalse(PanelGate().runs) // as installed
        assertFalse(PanelGate().pcSays(true).runs) // on only on the PC
        val on = PanelGate().chosen(true)
        assertTrue(on.runs)
        val refused = on.pcSays(false) // on only here: also after a restart of the phone, and with a PC too old to say "panel"
        assertFalse(refused.runs)
        assertTrue(refused.on) // the choice stays, for when the PC says otherwise
        assertTrue(refused.pcSays(true).runs)
        assertTrue(refused.chosen(true).runs)
        assertFalse(on.chosen(false).runs)
        assertFalse(on.chosen(false).pcSays(true).runs) // turned off here, the PC can't turn it on
    }

    /** Every way in goes through the gate, and the listener lets go when the service isn't there. */
    @Test fun nothing_starts_around_the_gate() {
        val service = File("src/main/java/org/thekos/phone/PhonePanelService.kt").readText()
        assertTrue(service.contains("if (!foreground() || !PanelChoice.gate(this).runs) { stopSelf(); return START_NOT_STICKY }"))
        assertTrue(service.contains("if (PanelChoice.gate(context).runs) PhonePanelService.start(context, front = false)"))
        assertTrue(service.contains("if (g.runs) PhonePanelService.start(c) else PhonePanelService.stop(c)"))
        assertEquals(2, Regex("""PhonePanelService\.start\(""").findAll(File("src/main/java/org/thekos/phone").listFiles()!!.joinToString("") { it.readText() }).count())
        assertTrue(File("src/main/java/org/thekos/phone/KosNotifications.kt").readText().contains("if (PhonePanelService.running == null) { requestUnbind(); return }"))
    }

    @Test fun away_from_home_it_tries_once_and_never_searches() {
        val r = PanelRetry()
        assertFalse(r.search(known = false))
        assertNull(r.failed(known = false))
        assertTrue(r.search(known = true))
        assertEquals(PanelRetry.WAITS.toList() + 900_000L, (0..6).map { r.failed(known = true) })
        assertTrue(r.search(known = true)) // every 15 minutes: the PC may have another address
        r.changed()
        assertEquals(15_000L, r.failed(known = true))
        assertFalse(r.search(known = true)) // only the saved addresses in between
    }

    @Test fun a_network_is_known_by_its_range_and_router() {
        assertEquals("192.168.0.0/24 192.168.0.1", LanSearch.key(LocalNet("192.168.0.57", 24), "192.168.0.1"))
        assertEquals("10.20.16.0/20 10.20.16.1", LanSearch.key(LocalNet("10.20.30.40", 20), "10.20.16.1"))
        assertNull(LanSearch.key(LocalNet("8.8.8.8", 24), ""))
    }

    @Test fun hello_says_whether_the_panel_is_on_and_an_older_PC_has_none() {
        assertTrue(PcInfo.parse(JSONObject("""{"t":"hello","v":4,"panel":true}""")).panel)
        assertFalse(PcInfo.parse(JSONObject("""{"t":"hello","v":3}""")).panel)
        assertTrue(Requests.auth(1, "i", "t", link = true).getBoolean("link"))
        assertFalse(Requests.auth(1, "i", "t").has("link")) // the app's own line stays as an older PC knows it
    }

    /** What a notification says never reaches a log or a file: nothing in the app writes either from the panel's code. */
    @Test fun the_panel_s_code_writes_no_log_and_no_file() {
        for (name in listOf("PanelMirror.kt", "KosNotifications.kt", "PhonePanelService.kt", "PanelScreen.kt", "PanelMoves.kt")) {
            val text = File("src/main/java/org/thekos/phone/$name").readText()
            assertFalse(name, Regex("""\bLog\.|println|printStackTrace|FileOutputStream|openFileOutput|\.writeText""").containsMatchIn(text))
        }
    }

    /** Nothing starts by itself with the panel off: the service isn't exported, and the listener is Android's only. */
    @Test fun the_manifest_keeps_the_panel_to_itself() {
        val xml = File("src/main/AndroidManifest.xml").readText()
        assertTrue(xml.contains("""android:name=".PhonePanelService" android:exported="false" android:foregroundServiceType="connectedDevice""""))
        assertTrue(xml.contains("android.permission.BIND_NOTIFICATION_LISTENER_SERVICE"))
        assertFalse(xml.contains("QUERY_ALL_PACKAGES") || xml.contains("SCHEDULE_EXACT_ALARM") || xml.contains("REQUEST_IGNORE_BATTERY"))
    }
}
