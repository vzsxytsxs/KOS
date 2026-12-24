package org.thekos.phone

import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** Protocol version 3 (docs/phone-api.md): typing into KOS couch mode's text field from the phone. */
class ProtocolV3Test {
    @Test fun hello_says_version_3() {
        assertEquals(3, PcInfo.parse(JSONObject("""{"t":"hello","v":3,"pc":"PC"}""")).version)
    }

    @Test fun state_carries_typing_and_its_label_only_when_changed() {
        val open = PcState().apply(JSONObject("""{"typing":true,"typingLabel":"Search games"}"""))
        assertTrue(open.typing)
        assertEquals("Search games", open.typingLabel)
        val later = open.apply(JSONObject("""{"cpu":12}""")) // a line without them keeps both
        assertTrue(later.typing)
        assertEquals("Search games", later.typingLabel)
        val closed = later.apply(JSONObject("""{"typing":false,"typingLabel":""}"""))
        assertFalse(closed.typing)
        assertEquals("", closed.typingLabel)
        assertEquals(60, PcState().apply(JSONObject("""{"typingLabel":"${"x".repeat(100)}"}""")).typingLabel.length) // at most 60
        assertTrue(PcState().apply(JSONObject("""{"typing":1}""")).typing)
        assertFalse(PcState().apply(JSONObject("""{"typing":"yes"}""")).typing)
        assertFalse(PcState().typing) // a version 2 PC never says it: no card
    }

    @Test fun the_cleaner_strips_every_control_character_and_the_line_separators() {
        assertEquals("abc", Typing.clean("a\tb\nc"))
        assertEquals("ab", Typing.clean("a\r\u0000\u001b\u007f\u0085\u009fb")) // C0, DEL, C1
        assertEquals("ab", Typing.clean("a" + Char(0x2028) + Char(0x2029) + "b"))
        assertEquals("olá 😀 çé", Typing.clean("olá 😀 çé")) // printable text and emoji stay as they are
        assertEquals("👍🏽 👨‍👩‍👧", Typing.clean("👍🏽 👨‍👩‍👧")) // the joiner inside an emoji is not a control character
    }

    @Test fun the_cleaner_drops_lone_surrogates() {
        assertEquals("ab", Typing.clean("a\uD83Db")) // a high one alone
        assertEquals("ab", Typing.clean("a\uDE00b")) // a low one alone
        assertEquals("a", Typing.clean("a\uD83D")) // a high one at the end
    }

    @Test fun the_cleaner_cuts_at_200_without_splitting_an_emoji() {
        assertEquals("x".repeat(200), Typing.clean("x".repeat(250)))
        assertEquals("x".repeat(200), Typing.clean("x".repeat(200)))
        // 199 characters then an emoji (two UTF-16 units): it doesn't fit whole, so it is left out, never half of it
        assertEquals("x".repeat(199), Typing.clean("x".repeat(199) + "😀" + "y"))
        assertEquals("x".repeat(198) + "😀", Typing.clean("x".repeat(198) + "😀" + "y"))
        assertEquals(200, Typing.clean("😀".repeat(150)).length)
        // control characters don't count towards the 200
        assertEquals("x".repeat(200), Typing.clean("\n".repeat(50) + "x".repeat(200)))
    }

    @Test fun a_type_line_is_cleaned_and_fits_the_pcs_1024_bytes() {
        assertTrue(JSONObject("""{"t":"type","n":5,"text":"hello","enter":false}""").sameJson(Requests.type(5, "hello", false)))
        assertTrue(JSONObject("""{"t":"type","n":6,"text":"ab","enter":true}""").sameJson(Requests.type(6, "a\nb", true)))
        assertEquals(200, Requests.type(7, "x".repeat(300), false).getString("text").length)
        // the longest a cleaned line can be in UTF-8: 200 quotes (each escaped) or 200 three-byte characters
        for (worst in listOf("\"".repeat(300), "\\".repeat(300), "語".repeat(300), "😀".repeat(300)))
            assertTrue(Requests.type(Int.MAX_VALUE, worst, true).toString().toByteArray(Charsets.UTF_8).size < 1024)
    }

    @Test fun the_pacer_sends_the_first_change_at_once_and_the_latest_after_100_ms() {
        val p = TypePacer()
        assertEquals("a", p.change("a", 1000))
        assertNull(p.change("ab", 1030)) // within 100 ms: held
        assertNull(p.change("abc", 1060)) // replaces what was held
        assertEquals(40, p.waitMs(1060))
        assertNull(p.due(1099)) // not yet
        assertEquals("abc", p.due(1100)) // only the latest
        assertNull(p.due(1300)) // nothing held any more
        assertEquals("abcd", p.change("abcd", 1300)) // after a pause: at once again
    }

    @Test fun the_pacer_never_sends_more_than_one_line_per_100_ms() {
        val p = TypePacer()
        val sentAt = mutableListOf<Long>()
        var text = ""
        for (t in 0L..2000L step 7) { // a fast typist, a key every 7 ms, the timer checked at every key
            text += "x"
            p.change(text, t)?.let { sentAt.add(t) }
            p.due(t)?.let { sentAt.add(t) }
        }
        p.due(2100)?.let { sentAt.add(2100) }
        assertTrue(sentAt.size in 18..22)
        assertTrue(sentAt.zipWithNext().all { (a, b) -> b - a >= 100 })
    }

    @Test fun the_pacer_does_not_resend_the_same_text() {
        val p = TypePacer()
        assertEquals("a", p.change("a", 0))
        assertNull(p.change("ab", 50))
        assertNull(p.change("a", 60)) // back to what the PC has: nothing held
        assertNull(p.pending)
        assertNull(p.due(200))
        assertNull(p.change("a", 300))
    }

    @Test fun enter_goes_at_once_with_the_latest_text_and_drops_what_was_held() {
        val p = TypePacer()
        assertEquals("a", p.change("a", 0))
        assertNull(p.change("ab", 20))
        assertEquals("ab", p.enter("ab", 30)) // not after the 100 ms
        assertNull(p.pending)
        assertNull(p.due(500)) // the held text never lands after its Enter
    }

    @Test fun a_new_field_starts_over() {
        val p = TypePacer()
        assertEquals("a", p.change("a", 0))
        p.reset()
        assertEquals("a", p.change("a", 10)) // same text, new field, within 100 ms: sent
    }
}
