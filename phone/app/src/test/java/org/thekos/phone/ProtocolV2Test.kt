package org.thekos.phone

import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.util.Base64

/** Protocol version 2 (docs/phone-api.md): what the PC sends is read within bounds, and the phone sends only the closed list. */
class ProtocolV2Test {
    private fun b64(bytes: ByteArray) = Base64.getEncoder().encodeToString(bytes)
    private val jpeg = byteArrayOf(0xFF.toByte(), 0xD8.toByte(), 0xFF.toByte(), 0xE0.toByte(), 1, 2, 3)

    @Test fun hello_carries_the_screenshot_switch_off_unless_said() {
        assertEquals(PcInfo(2, "", false, true), PcInfo.parse(JSONObject("""{"t":"hello","v":2,"power":false,"shot":true}""")))
        assertEquals(false, PcInfo.parse(JSONObject("""{"t":"hello","v":2,"power":true}""")).shot) // a PC that doesn't send it: hidden
        assertEquals("Turn on Screenshots in KOS Toolbox (Settings › Phone).", Replies.text(StringsXml.en, "shot-off"))
    }

    @Test fun hello_carries_the_clip_switch_off_unless_said() {
        assertEquals(true, PcInfo.parse(JSONObject("""{"t":"hello","v":2,"clip":true}""")).clip)
        assertEquals(false, PcInfo.parse(JSONObject("""{"t":"hello","v":2,"shot":true}""")).clip) // an older PC: hidden
        assertEquals("Turn on Save clip in KOS Toolbox (Settings › Phone).", Replies.text(StringsXml.en, "clip-off"))
        assertEquals("12 clips an hour from phones: try again later.", Replies.text(StringsXml.en, "clip-limit"))
    }

    @Test fun hello_carries_the_version_the_mac_and_the_power_switch() {
        assertEquals(PcInfo(2, "AA:BB:CC:0D:0E:0F", true), PcInfo.parse(JSONObject("""{"t":"hello","v":2,"pc":"PC","mac":"aa:bb:cc:0d:0e:0f","power":true}""")))
        assertEquals(PcInfo(2, "", true), PcInfo.parse(JSONObject("""{"t":"hello","v":2,"mac":"aa-bb-cc-0d-0e-0f","power":1}"""))) // a bad MAC is dropped; 1 = on
        assertEquals(PcInfo(2, "", false), PcInfo.parse(JSONObject("""{"t":"hello","v":2,"mac":"","power":"yes"}""")))
        assertEquals(PcInfo(1, "", false), PcInfo.parse(JSONObject("""{"t":"hello","v":1,"pc":"PC"}"""))) // version 1: nothing new
        assertEquals(1, PcInfo.parse(JSONObject("""{"t":"hello"}""")).version)
    }

    @Test fun state_says_which_library_game_is_open() {
        val s = PcState().apply(JSONObject("""{"gamemode":true,"game":"Counter-Strike 2","gameId":"steam:730"}"""))
        assertEquals("steam:730", s.gameId)
        assertEquals("steam:730", s.apply(JSONObject("""{"cpu":3}""")).gameId) // a line without it keeps it
        assertEquals("", s.apply(JSONObject("""{"gameId":""}""")).gameId)
        assertEquals("", s.apply(JSONObject("""{"gameId":"steam:7\u00030"}""")).gameId) // a control character: not a library id
        assertEquals("", PcState().gameId)
    }

    @Test fun games_are_read_in_the_pc_s_order_and_ids_that_couldn_t_be_sent_back_are_left_out() {
        val longId = "added:c:\\" + "x".repeat(1000)
        val m = JSONObject().put("t", "games").put("games", org.json.JSONArray()
            .put(JSONObject("""{"id":"steam:730","name":"Counter-Strike 2","launcher":"Steam","lastPlayed":1765000000,"profile":"Competitive"}"""))
            .put(JSONObject("""{"id":"","name":"empty"}"""))
            .put(JSONObject().put("id", longId).put("name", "too long"))
            .put(JSONObject().put("id", "riot:valorant.live\n").put("name", "control"))
            .put(JSONObject("""{"id":"added:c:\\games\\old\\game.exe","name":"Old","lastPlayed":-5}"""))
            .put(JSONObject("""{"id":"steam:730","name":"Counter-Strike 2 (second library folder)"}""")) // a repeated id: the first is kept
            .put("not an object"))
        val games = Games.parse(m)
        assertEquals(listOf("steam:730", "added:c:\\games\\old\\game.exe"), games.map { it.id })
        assertEquals(Game("steam:730", "Counter-Strike 2", "Steam", 1765000000L, "Competitive"), games[0])
        assertEquals(0L, games[1].lastPlayed) // unknown or nonsense: 0
        assertEquals("", games[1].profile)
        assertEquals(emptyList<Game>(), Games.parse(JSONObject("""{"t":"games"}""")))
        val many = org.json.JSONArray().apply { repeat(400) { put(JSONObject().put("id", "steam:$it").put("name", "G$it")) } }
        assertEquals(Games.MAX, Games.parse(JSONObject().put("games", many)).size)
    }

    @Test fun a_cover_is_a_jpeg_of_at_most_48_KB() {
        val (id, bytes) = Games.cover(JSONObject().put("id", "steam:730").put("image", b64(jpeg)))!!
        assertEquals("steam:730", id)
        assertTrue(bytes.contentEquals(jpeg))
        assertNull(Games.cover(JSONObject().put("id", "steam:730").put("image", b64(byteArrayOf(0x89.toByte(), 0x50, 0x4E, 0x47))))) // a PNG
        assertNull(Games.cover(JSONObject().put("id", "steam:730").put("image", "!!not base64!!")))
        assertNull(Games.cover(JSONObject().put("id", "steam:730").put("image", b64(jpeg + ByteArray(Games.MAX_COVER))))) // over 48 KB
        assertNotNull(Games.cover(JSONObject().put("id", "steam:730").put("image", b64(jpeg + ByteArray(Games.MAX_COVER - jpeg.size)))))
        assertNull(Games.cover(JSONObject().put("id", "").put("image", b64(jpeg))))
        assertNull(Games.cover(JSONObject().put("id", "steam:730")))
    }

    @Test fun the_sound_is_read_within_bounds_with_flags_as_true_or_1() {
        val a = Audio.parse(JSONObject("""{"t":"audio","volume":140,"muted":1,
            "outputs":[{"id":"0123456789ab","name":"Speakers","default":true},{"id":"../../x","name":"bad"},{"id":"ABCDEF012345","name":"Headset","default":0}],
            "apps":[{"id":"aaaaaaaaaaaa","name":"Spotify","volume":-3,"muted":false},{"id":"short","name":"bad"}]}"""))
        assertEquals(100, a.volume)
        assertTrue(a.muted)
        assertEquals(listOf(AudioOutput("0123456789ab", "Speakers", true), AudioOutput("ABCDEF012345", "Headset", false)), a.outputs)
        assertEquals(listOf(AudioApp("aaaaaaaaaaaa", "Spotify", 0, false)), a.apps)
        val empty = Audio.parse(JSONObject("""{"t":"audio"}"""))
        assertEquals(Audio(0, false, emptyList(), emptyList()), empty)
    }

    @Test fun the_session_summary_hides_what_wasn_t_measured() {
        val s = SessionSummary.parse(JSONObject("""{"t":"session","game":"Portal 2","minutes":42,"fps":143,"low1":-1,"cpuTemp":78,"gpuTemp":-7,"summary":"42 min of Portal 2."}"""))
        assertEquals(SessionSummary("Portal 2", 42, 143, -1, 78, -1, "42 min of Portal 2."), s)
        assertEquals(listOf("Played" to "42 min", "Average FPS" to "143", "CPU average" to "78 °C"), s.lines(StringsXml.en))
        val all = s.copy(low1 = 98, gpuTemp = 71).lines(StringsXml.en).map { it.first }
        assertEquals(listOf("Played", "Average FPS", "1 % low", "CPU average", "GPU average"), all)
        val bare = SessionSummary.parse(JSONObject("""{"t":"session"}"""))
        assertEquals(listOf("Played" to "0 min"), bare.lines(StringsXml.en)) // nothing measured: only the time
    }

    @Test fun a_screenshot_is_a_jpeg_and_its_file_name_is_cleaned() {
        val s = Shot.parse(JSONObject().put("image", b64(jpeg)).put("w", 1600).put("h", 900).put("file", "KOS 2026-12-08 21.04.11.jpg"))!!
        assertTrue(s.image.contentEquals(jpeg))
        assertEquals(1600 to 900, s.w to s.h)
        assertEquals("KOS 2026-12-08 21.04.11.jpg", s.file)
        assertEquals("evil.jpg", Shot.parse(JSONObject().put("image", b64(jpeg)).put("file", "..\\..\\Windows\\evil.jpg"))!!.file)
        assertEquals("KOS screenshot.jpg", Shot.parse(JSONObject().put("image", b64(jpeg)).put("file", "run.exe"))!!.file)
        assertEquals("KOS screenshot.jpg", Shot.parse(JSONObject().put("image", b64(jpeg)))!!.file)
        assertNull(Shot.parse(JSONObject().put("image", b64(jpeg + ByteArray(Shot.MAX))))) // over 700 KB
        assertNull(Shot.parse(JSONObject().put("image", b64(byteArrayOf(1, 2, 3, 4)))))
    }

    @Test fun the_phone_sends_only_the_closed_list() {
        fun same(json: String, m: JSONObject?) = assertTrue("$json vs $m", m != null && JSONObject(json).sameJson(m))
        same("""{"t":"games","n":1}""", Requests.games(1))
        same("""{"t":"cover","n":2,"id":"steam:730"}""", Requests.cover(2, "steam:730"))
        same("""{"t":"play","n":3,"id":"steam:730"}""", Requests.play(3, "steam:730"))
        same("""{"t":"power","n":4,"action":"lock"}""", Requests.power(4, "lock"))
        same("""{"t":"audio","n":5}""", Requests.audio(5))
        same("""{"t":"volume","n":6,"value":40}""", Requests.volume(6, 40))
        same("""{"t":"volume","n":6,"app":"aaaaaaaaaaaa","value":100}""", Requests.volume(6, 140, "aaaaaaaaaaaa"))
        same("""{"t":"mute","n":7,"value":1}""", Requests.mute(7, true))
        same("""{"t":"mute","n":7,"app":"aaaaaaaaaaaa","value":0}""", Requests.mute(7, false, "aaaaaaaaaaaa"))
        same("""{"t":"output","n":8,"id":"0123456789ab"}""", Requests.output(8, "0123456789ab"))
        same("""{"t":"media","n":9,"key":"playpause"}""", Requests.media(9, "playpause"))
        same("""{"t":"shot","n":10}""", Requests.shot(10))
        assertNull(Requests.play(11, "added:" + "\\".repeat(500))) // each backslash doubles in JSON: over the PC's 1024 bytes
        for (bad in listOf("hibernate", "logoff", "")) try { Requests.power(12, bad); throw AssertionError("sent power $bad") } catch (_: IllegalArgumentException) { }
        try { Requests.media(13, "stop"); throw AssertionError("sent media stop") } catch (_: IllegalArgumentException) { }
    }

    @Test fun save_clip_shows_only_while_the_replay_records_and_its_refusals_say_why() {
        assertTrue(JSONObject("""{"t":"clip","n":14}""").sameJson(Requests.clip(14)))
        assertFalse(PcState().replay) // a PC that never says: no button
        val on = PcState().apply(JSONObject("""{"replay":true}"""))
        assertTrue(on.replay)
        assertTrue(on.apply(JSONObject("""{"cpu":3}""")).replay) // a line without it keeps it
        assertFalse(on.apply(JSONObject("""{"replay":false}""")).replay)
        for (code in listOf("replay-off", "replay-not-recording", "replay-unavailable", "clip-busy", "clip-off", "clip-limit"))
            assertFalse(code, Replies.text(StringsXml.en, code).startsWith("The PC refused:"))
    }

    @Test fun covers_are_asked_one_at_a_time_and_each_once() {
        val q = CoverQueue()
        assertEquals("a", q.want("a"))
        assertNull(q.want("b")) // "a" is in flight
        assertNull(q.want("c"))
        q.cancel("b") // scrolled away before its turn
        assertEquals("c", q.answered("a"))
        assertNull(q.want("a")) // answered: never asked again
        assertNull(q.answered(null)) // cover-none for "c"
        assertNull(q.want("c"))
        assertEquals("d", q.want("d"))
        q.reset() // the connection dropped with "d" in flight
        assertNull(q.inFlight)
        assertEquals("d", q.want("d")) // asked again on the new connection
    }

    @Test fun refusals_say_what_to_do() {
        assertTrue("Power from the phone" in Replies.text(StringsXml.en, "power-off"))
        assertTrue("3 seconds" in Replies.text(StringsXml.en, "shot-busy"))
        assertFalse(Replies.text(StringsXml.en, "game-unknown").startsWith("The PC refused:"))
        for (code in listOf("game-failed", "power-failed", "audio-unknown", "audio-failed", "shot-failed"))
            assertFalse(code, Replies.text(StringsXml.en, code).startsWith("The PC refused:"))
    }
}
