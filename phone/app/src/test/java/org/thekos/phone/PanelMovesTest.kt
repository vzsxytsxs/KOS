package org.thekos.phone

import org.json.JSONObject
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.File
import java.io.IOException
import java.io.OutputStream
import java.util.Base64
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit

/** Protocol version 5 on the phone, without Android: a file from the PC, a picture to it, and the parts that are off. */
class PanelMovesTest {
    private class Place(private val full: Int = Int.MAX_VALUE) : FilePlace {
        val bytes = ByteArrayOutputStream()
        var finished = false
        var dropped = false
        var refuse = false
        override val out = object : OutputStream() {
            override fun write(b: Int) = write(byteArrayOf(b.toByte()))
            override fun write(b: ByteArray, off: Int, len: Int) { if (bytes.size() + len > full) throw IOException("full"); bytes.write(b, off, len) }
        }
        override fun finish() { if (refuse) throw IllegalStateException("no"); finished = true }
        override fun drop() { dropped = true }
    }

    private class Inbox(val place: Place? = Place()) {
        val sent = ArrayList<JSONObject>()
        val names = ArrayList<String>()
        val here = ArrayList<String>()
        val files = FileIn({ name, _ -> names += name; place }, { sent += it }, { here += it })
        fun file(n: Int, size: Long, name: String = "a.txt") = files.file(JSONObject().put("t", "l-file").put("n", n).put("name", name).put("size", size))
        fun data(n: Int, bytes: ByteArray) = files.data(JSONObject().put("t", "l-data").put("n", n).put("data", Base64.getEncoder().encodeToString(bytes)))
        fun last() = sent.last().let { it.getString("t") + (if (it.has("size")) " ${it.getLong("size")}" else "") + (if (it.has("ok")) " ${it.getBoolean("ok")}" else "") }
    }

    @Test fun a_file_arrives_whole_and_only_then_is_put_in_its_place() {
        val i = Inbox()
        i.file(4, 5)
        assertEquals("l-go", i.last())
        i.data(4, byteArrayOf(1, 2, 3))
        assertEquals("l-got 3", i.last())
        assertFalse(i.place!!.finished)
        i.data(4, byteArrayOf(4, 5))
        assertEquals("l-done true", i.last())
        assertTrue(i.place.finished)
        assertArrayEquals(byteArrayOf(1, 2, 3, 4, 5), i.place.bytes.toByteArray())
        assertEquals(listOf("a.txt"), i.here)
        i.data(4, byteArrayOf(6)) // after its end: nothing
        assertEquals(4, i.sent.size)
    }

    @Test fun an_empty_file_is_a_file() {
        val i = Inbox()
        i.file(1, 0)
        assertEquals("l-done true", i.last())
        assertTrue(i.place!!.finished)
    }

    @Test fun what_goes_wrong_leaves_nothing_behind_and_the_PC_hears_it() {
        Inbox().let { it.file(1, 2); it.data(1, byteArrayOf(1, 2, 3)); assertEquals("l-done false", it.last()); assertTrue(it.place!!.dropped) } // more than it said
        Inbox(Place(full = 2)).let { it.file(1, 9); it.data(1, byteArrayOf(1, 2, 3)); assertEquals("l-done false", it.last()); assertTrue(it.place!!.dropped) }
        Inbox(Place().apply { refuse = true }).let { it.file(1, 1); it.data(1, byteArrayOf(1)); assertEquals("l-done false", it.last()); assertTrue(it.place!!.dropped); assertTrue(it.here.isEmpty()) }
        Inbox(null).let { it.file(1, 1); assertEquals("l-done false", it.last()); assertEquals(1, it.sent.size) } // the part is off, or no room
        Inbox().let { it.file(1, 5); it.files.data(JSONObject("""{"t":"l-data","n":1,"data":"%%%"}""")); assertEquals("l-done false", it.last()) }
        Inbox().let { it.file(1, PanelParts.MAX_FILE + 1); assertEquals("l-done false", it.last()); assertTrue(it.names.isEmpty()) }
        Inbox().let { it.file(1, -1); assertEquals("l-done false", it.last()) }
    }

    @Test fun stopped_on_the_PC_or_dropped_it_is_deleted_and_nothing_is_answered() {
        val i = Inbox()
        i.file(1, 5); i.data(1, byteArrayOf(1))
        i.files.stop(2) // another one's
        assertFalse(i.place!!.dropped)
        val before = i.sent.size
        i.files.stop(1)
        assertTrue(i.place.dropped)
        i.data(1, byteArrayOf(2))
        assertEquals(before, i.sent.size)
        Inbox().let { it.file(1, 5); it.files.drop(); assertTrue(it.place!!.dropped) }
    }

    @Test fun turned_off_in_the_middle_the_PC_hears_it_instead_of_waiting() {
        val i = Inbox()
        i.files.off()
        assertTrue(i.sent.isEmpty()) // nothing under way
        i.file(3, 5); i.data(3, byteArrayOf(1))
        i.files.off()
        assertTrue(i.place!!.dropped)
        assertEquals("l-done false", i.last())
        assertEquals(3, i.sent.last().getInt("n"))
        val sent = LinkedBlockingQueue<JSONObject>()
        val out = PictureOut { sent.add(it) }
        out.off()
        assertTrue(sent.isEmpty())
        val t = Thread { out.run(7, "a.jpg", 10L * PanelParts.WINDOW, ByteArrayInputStream(ByteArray(10 * PanelParts.WINDOW))) }.apply { start() }
        repeat(9) { sent.poll(5, TimeUnit.SECONDS) }
        out.off()
        t.join(3000)
        assertFalse(t.isAlive)
        sent.single().let { assertEquals("l-done", it.getString("t")); assertEquals(7, it.getInt("n")); assertFalse(it.getBoolean("ok")) }
    }

    @Test fun a_name_from_the_PC_is_only_a_name() {
        assertEquals("b.txt", PanelParts.name("../../a/b.txt"))
        assertEquals("b.txt", PanelParts.name("C:\\a\\b.txt"))
        assertEquals("nomedia", PanelParts.name(".nomedia"))
        assertEquals("ab", PanelParts.name("a\u0000\nb"))
        assertEquals("file", PanelParts.name("../"))
        assertEquals(120, PanelParts.name("x".repeat(500)).length)
    }

    @Test fun a_picture_goes_no_further_ahead_than_the_window_and_arrives_whole() {
        val sent = LinkedBlockingQueue<JSONObject>()
        val out = PictureOut { sent.add(it) }
        val picture = ByteArray(PanelParts.WINDOW + 3 * PanelParts.PART + 7) { (it * 31).toByte() }
        val t = Thread { out.run(9, "IMG.jpg", picture.size.toLong(), ByteArrayInputStream(picture)) }.apply { start() }
        fun next() = sent.poll(5, TimeUnit.SECONDS)!!
        next().let { assertEquals("l-send", it.getString("t")); assertEquals(picture.size.toLong(), it.getLong("size")); assertEquals("IMG.jpg", it.getString("name")) }
        val got = ByteArrayOutputStream()
        repeat(8) { got.write(Base64.getDecoder().decode(next().getString("data"))) }
        assertNull(sent.poll(300, TimeUnit.MILLISECONDS)) // eight parts, none acknowledged: it waits
        out.got(JSONObject().put("n", 8).put("size", PanelParts.WINDOW)) // another one's
        assertNull(sent.poll(200, TimeUnit.MILLISECONDS))
        while (got.size() < picture.size) {
            out.got(JSONObject().put("n", 9).put("size", got.size()))
            while (true) { val m = sent.poll(300, TimeUnit.MILLISECONDS) ?: break; if (m.getString("t") == "l-done") { assertTrue(m.getBoolean("ok")); break }; got.write(Base64.getDecoder().decode(m.getString("data"))) }
        }
        assertArrayEquals(picture, got.toByteArray())
        t.join(3000)
        assertFalse(t.isAlive)
    }

    @Test fun a_picture_stopped_says_nothing_more_and_one_cut_short_says_no() {
        val sent = LinkedBlockingQueue<JSONObject>()
        val out = PictureOut { sent.add(it) }
        val t = Thread { out.run(1, "a.jpg", 10L * PanelParts.WINDOW, ByteArrayInputStream(ByteArray(10 * PanelParts.WINDOW))) }.apply { start() }
        repeat(9) { sent.poll(5, TimeUnit.SECONDS) }
        out.stop(1)
        t.join(3000)
        assertFalse(t.isAlive)
        assertTrue(sent.isEmpty())
        out.run(2, "a.jpg", 100, ByteArrayInputStream(ByteArray(40))) // it changed meanwhile
        assertFalse(sent.last().getBoolean("ok"))
    }

    @Test fun each_part_only_when_on_and_possible_and_never_for_an_older_PC() {
        val all = PanelItem.ALL.toSet()
        assertEquals(PanelItem.ALL, PanelItem.can(all, 5, 35, photos = true, listener = true))
        assertTrue(PanelItem.can(all, 4, 35, photos = true, listener = true).isEmpty())
        assertTrue(PanelItem.can(emptySet(), 5, 35, photos = true, listener = true).isEmpty()) // as installed
        assertFalse(PanelItem.FILES in PanelItem.can(all, 5, 28, photos = true, listener = true))
        assertFalse(PanelItem.PHOTOS in PanelItem.can(all, 5, 35, photos = false, listener = true))
        assertFalse(PanelItem.CALLS in PanelItem.can(all, 5, 35, photos = true, listener = false))
        val status = PanelStatus(64, false, -1, 0, ring = false, notes = true)
        assertFalse(status.line().has("can")) // the line an older PC knows
        assertEquals(1, status.copy(can = listOf("clip")).line().getJSONArray("can").length())
    }

    @Test fun pictures_and_a_call_are_told_only_while_they_are_on() {
        val m = PanelMirror({ "jpg" }) { null }
        val status = PanelStatus(64, false, -1, 0, ring = false, notes = false)
        val marina = PanelCall(PanelLimits.id("c"), "Marina", decline = true, silence = true, silenced = false)
        fun kinds() = m.take(100).map { it.getString("t") }
        m.status(status); m.photos(listOf("a", "b")); m.call(marina)
        assertEquals(listOf("l-status"), kinds())
        m.status(status.copy(can = PanelItem.ALL))
        assertEquals(listOf("l-status", "l-call", "l-photos", "l-photo", "l-photo"), kinds()) // without the notification access too
        m.photos(listOf("c", "a"))
        assertEquals(listOf("l-photos", "l-photo"), kinds()) // only the new one's picture
        m.call(PanelCall.NONE)
        assertEquals("", m.take(100).single().getString("id"))
        m.status(status); assertEquals(listOf("l-status"), kinds())
        m.status(status.copy(can = PanelItem.ALL)); assertEquals(listOf("l-status", "l-photos", "l-photo", "l-photo"), kinds())
    }

    @Test fun a_call_that_rings_and_only_that() {
        assertTrue(rings(call = true, type = 1, fullScreen = false))
        assertTrue(rings(call = true, type = 0, fullScreen = true)) // before Android 12's own style
        assertFalse(rings(call = true, type = 0, fullScreen = false)) // under way, or missed
        assertFalse(rings(call = true, type = 2, fullScreen = true)) // under way, or a call being screened (3)
        assertFalse(rings(call = true, type = 3, fullScreen = true))
        assertFalse(rings(call = false, type = 1, fullScreen = true)) // an alarm
    }

    @Test fun the_ringer_is_silenced_for_one_call_and_put_back_as_it_was() {
        var saved = false
        var normal = true
        var allowed = true
        val done = ArrayList<Boolean>()
        val h = Hush({ saved }, { saved = it }, { normal }) { on -> if (allowed) done += on; allowed }
        h.over()
        assertTrue(done.isEmpty()) // nothing was silenced from here
        assertTrue(h.on()); assertTrue(h.on())
        assertEquals(listOf(true), done)
        assertTrue(h.quiet)
        h.over(); h.over()
        assertEquals(listOf(true, false), done)
        normal = false // on vibrate already: left alone, before and after
        assertTrue(h.quiet); assertTrue(h.on()); h.over()
        assertEquals(2, done.size)
        normal = true; allowed = false
        assertFalse(h.on())
        assertFalse(saved)
    }

    @Test fun the_PC_s_new_requests_are_checked() {
        val id = PanelLimits.id("k")
        fun ask(json: String) = PanelAsk.parse(JSONObject(json))
        assertEquals("hi\nthere", ask("""{"t":"l-clip","n":1,"text":"hi\nthere"}""")!!.text)
        assertEquals("decline", ask("""{"t":"l-call","n":1,"id":"$id","key":"decline"}""")!!.key)
        assertEquals(id, ask("""{"t":"l-get","n":1,"id":"$id"}""")!!.id)
        for (bad in listOf("""{"t":"l-clip","n":1}""", """{"t":"l-clip","n":1,"text":"${"x".repeat(20_001)}"}""", """{"t":"l-call","n":1,"id":"$id","key":"answer"}""", """{"t":"l-call","n":1,"key":"decline"}""",
            """{"t":"l-get","n":1,"id":"content://x"}""", """{"t":"l-get","n":1}""")) assertNull(bad, ask(bad))
    }

    @Test fun a_copied_text_goes_only_when_there_is_one_and_it_fits() {
        assertEquals(R.string.panel_share_none, ShareToPc.send(""))
        assertEquals(R.string.panel_share_none, ShareToPc.send(" \n"))
        assertEquals(R.string.panel_share_long, ShareToPc.send("x".repeat(4001)))
        assertNull(ShareToPc.problem("x".repeat(4000)))
        assertEquals(R.string.panel_share_away, ShareToPc.send("hi")) // the background connection isn't there: said, not lost in silence
    }

    @Test fun the_share_entry_is_off_until_its_part_is_on_and_no_storage_wide_permission_is_asked() {
        val xml = File("src/main/AndroidManifest.xml").readText()
        assertTrue(Regex("""android:name="\.ShareToPc"\s+android:enabled="false"""").containsMatchIn(xml))
        for (no in listOf("MANAGE_EXTERNAL_STORAGE", "WRITE_EXTERNAL_STORAGE", "READ_PHONE_STATE", "ANSWER_PHONE_CALLS", "READ_CALL_LOG", "READ_CONTACTS", "ACCESS_MEDIA_LOCATION")) assertFalse(no, xml.contains(no))
    }
}
