package org.thekos.phone

import com.google.zxing.BinaryBitmap
import com.google.zxing.RGBLuminanceSource
import com.google.zxing.common.HybridBinarizer
import com.google.zxing.qrcode.QRCodeReader
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class ProtocolTest {
    private val fp = "AB".repeat(32)

    @Test fun a_pairing_link_from_the_toolbox_is_read() {
        val l = PairLink.parse("kos://pair?h=192.168.1.20,10.0.0.5&p=47913&f=${fp.lowercase()}&c=abcdefghijklmnopqrstuv")!!
        assertEquals(listOf("192.168.1.20", "10.0.0.5"), l.hosts)
        assertEquals(47913, l.port)
        assertEquals(fp, l.fingerprint)
        assertEquals("abcdefghijklmnopqrstuv", l.code)
    }

    @Test fun a_link_to_an_address_outside_the_local_network_or_malformed_is_refused() {
        val code = "abcdefghijklmnopqrstuv"
        for (bad in listOf(
            "kos://pair?h=8.8.8.8&p=47913&f=$fp&c=$code",           // public
            "kos://pair?h=example.com&p=47913&f=$fp&c=$code",       // a name: nothing is looked up
            "kos://pair?h=172.32.0.1&p=47913&f=$fp&c=$code",        // just outside 172.16/12
            "kos://pair?h=192.168.1.300&p=47913&f=$fp&c=$code",
            "kos://pair?h=192.168.1.2&p=0&f=$fp&c=$code",
            "kos://pair?h=192.168.1.2&p=47913&f=ABC&c=$code",
            "kos://pair?h=192.168.1.2&p=47913&f=$fp&c=short",
            "kos://pair?h=192.168.1.2&p=47913&f=$fp&c=has space in it!!",
            "https://pair?h=192.168.1.2&p=47913&f=$fp&c=$code",
            "kos://pair?h=192.168.1.2&p=47913&f=$fp",
        )) assertNull(bad, PairLink.parse(bad))
        assertEquals(listOf("192.168.1.2"), PairLink.parse("kos://pair?h=8.8.8.8,192.168.1.2&p=1&f=$fp&c=$code")!!.hosts) // only the local one is kept
    }

    @Test fun private_ranges() {
        for (ok in listOf("10.1.2.3", "172.16.0.1", "172.31.255.255", "192.168.0.1", "169.254.1.1")) assertTrue(ok, PairLink.isPrivateIpv4(ok))
        for (no in listOf("8.8.8.8", "172.15.0.1", "100.64.0.1", "127.0.0.1", "0x0A.0.0.1", "10.0.0", "1.2.3.4.5", "")) assertFalse(no, PairLink.isPrivateIpv4(no))
    }

    @Test fun a_state_line_changes_only_its_fields() {
        val s = PcState().apply(JSONObject("""{"cpu":5,"gpuTemp":70,"profiles":["A","B"],"game":"Portal 2","gamemode":true}"""))
        val t = s.apply(JSONObject("""{"cpu":6,"game":""}"""))
        assertEquals(6, t.cpu)
        assertEquals(70, t.gpuTemp)
        assertEquals("", t.game)
        assertTrue(t.gamemode)
        assertEquals(listOf("A", "B"), t.profiles)
        assertEquals(-1, t.fps)
    }

    @Test fun the_games_own_profile_comes_and_goes() {
        val s = PcState().apply(JSONObject("""{"gamemode":true,"game":"Counter-Strike 2","gameProfile":"Competitive"}"""))
        assertEquals("Competitive", s.gameProfile)
        assertEquals("Competitive", s.apply(JSONObject("""{"cpu":3}""")).gameProfile) // a line without it keeps it
        assertEquals("", s.apply(JSONObject("""{"gamemode":false,"gameProfile":""}""")).gameProfile)
    }

    @Test fun warnings_for_heat_and_a_hung_game() {
        assertEquals(emptyList<Alert>(), Alerts.of(PcState(gpuTemp = 84, cpuTemp = 89)))
        assertEquals(listOf(Alert.GpuHot, Alert.CpuHot, Alert.GameHung), Alerts.of(PcState(gpuTemp = 85, cpuTemp = 90, hung = true)))
        assertEquals(emptyList<Alert>(), Alerts.of(PcState())) // unknown readings (-1) never warn
    }

    @Test fun the_toolbox_s_QR_code_reads_back_as_its_link() {
        val lines = javaClass.classLoader!!.getResource("qr-golden.txt")!!.readText().replace("\r", "").trimEnd('\n').split('\n')
        val link = lines[0]
        val rows = lines.drop(1)
        val size = rows.size
        val scale = 4
        val quiet = 4
        val w = (size + quiet * 2) * scale
        val pixels = IntArray(w * w) { 0xFFFFFFFF.toInt() }
        for (y in 0 until size) for (x in 0 until size) if (rows[y][x] == '#')
            for (dy in 0 until scale) for (dx in 0 until scale) pixels[((y + quiet) * scale + dy) * w + (x + quiet) * scale + dx] = 0xFF000000.toInt()
        val result = QRCodeReader().decode(BinaryBitmap(HybridBinarizer(RGBLuminanceSource(w, w, pixels))))
        assertEquals(link, result.text)
        assertNotNull(PairLink.parse(result.text))
    }

    @Test fun the_director_and_the_options_are_read_and_unknown_option_names_dropped() {
        val s = PcState().apply(JSONObject("""{"director":{"active":true,"game":"cs2.exe","cores":"2-7","load":46,"threads":[{"tid":12,"name":"Render","busy":60,"cpu":4,"decision":"own core"}],"moved":["discord.exe"]},"options":{"threadDirector":1,"heavyThreads":3,"evilKey":1},"held":["cleanMemory"]}"""))
        assertTrue(s.director.active)
        assertEquals("cs2.exe", s.director.game)
        assertEquals(46, s.director.load)
        assertEquals(DirectorThread(12, "Render", 60, 4, "own core"), s.director.threads.single())
        assertEquals(listOf("discord.exe"), s.director.moved)
        assertEquals(mapOf("threadDirector" to 1, "heavyThreads" to 3), s.options)
        assertEquals(listOf("cleanMemory"), s.held)
        val later = s.apply(JSONObject("""{"cpu":5}"""))
        assertEquals(s.director, later.director) // kept when a line doesn't hold it
        assertTrue(JSONObject("""{"t":"option","n":3,"key":"heavyThreads","value":2}""").sameJson(Requests.option(3, "heavyThreads", 2)))
    }

    @Test fun peripherals_are_read_with_their_settings_and_bad_ids_left_out() {
        val list = Peripheral.parse(JSONObject("""{"t":"devices","devices":[{"id":"ABC123ABC123","name":"Viper","kind":"mouse","dpi":800,"dpiMin":100,"dpiMax":26000,"dpiStep":50,"pollingHz":1000,"pollingRates":[125,1000],"effect":"static","color":65280,"settings":["dpi","polling","lighting"]},{"id":"../etc","name":"x"},{"id":"DEF456DEF456","name":"Dock","asleep":true}]}"""))
        assertEquals(listOf("ABC123ABC123", "DEF456DEF456"), list.map { it.id })
        val mouse = list[0]
        assertEquals(800, mouse.dpi)
        assertEquals(listOf(125, 1000), mouse.pollingRates)
        assertEquals(listOf("dpi", "polling", "lighting"), mouse.settings)
        assertNull(mouse.profile)
        assertTrue(list[1].asleep)
        assertTrue(JSONObject("""{"t":"device","n":4,"id":"ABC123ABC123","key":"lighting","value":1,"color":255}""").sameJson(Requests.device(4, "ABC123ABC123", "lighting", 1, 255)))
        assertFalse(Requests.device(5, "ABC123ABC123", "dpi", 1600).has("color"))
    }

    @Test fun a_terminal_line_is_sent_only_within_the_pc_s_limits() {
        assertTrue(JSONObject("""{"t":"term-in","n":7,"text":"dir C:\\"}""").sameJson(Requests.termIn(7, "dir C:\\")))
        assertNotNull(Requests.termIn(8, "a".repeat(900)))
        assertNull(Requests.termIn(9, "a".repeat(901)))
        assertNull(Requests.termIn(10, "\"".repeat(500))) // 500 characters, but over 1024 bytes once escaped
        assertTrue(JSONObject("""{"t":"term-open","n":1,"pin":"482916"}""").sameJson(Requests.termOpen(1, "482916")))
    }

    @Test fun the_terminal_screen_keeps_the_newest_output() {
        assertEquals("abcdef", TermScreen.append("abc", "def", 10))
        assertEquals("cdefgh", TermScreen.append("abcd", "efgh", 6))
        assertEquals("pin" in Replies.text(StringsXml.en, "term-pin").lowercase(), true)
        assertTrue("Explorer elevated" in Replies.text(StringsXml.en, "term-uac-off")) // UAC on, Explorer elevated: UAC off opens since 2026-12-13
        assertTrue("standard account" in Replies.text(StringsXml.en, "term-admin-account"))
        assertTrue("UAC off (after a restart) opens it" in Replies.text(StringsXml.en, "term-admin-account"))
    }

    @Test fun the_new_readings_the_grid_and_the_battery_are_read_within_bounds() {
        val s = PcState().apply(JSONObject("""{"t":"state","frameTimeUs":3424,"vramUsedMb":1331,"vramTotalMb":8192,"gpuClockMhz":1920,
            "director":{"active":true,"game":"g.exe","widenAt":85,"widenSeconds":10,"hotSeconds":4,"grid":[{"cpu":0,"role":"Avoided","busy":0,"thread":""},{"cpu":3,"role":"Own","busy":250,"thread":"RenderThread"}]}}"""))
        assertEquals(listOf(3424, 1331, 8192, 1920), listOf(s.frameTimeUs, s.vramUsedMb, s.vramTotalMb, s.gpuClockMhz))
        assertEquals(Triple(85, 10, 4), Triple(s.director.widenAt, s.director.widenSeconds, s.director.hotSeconds))
        assertEquals(listOf(DirectorCore(0, "Avoided", 0, ""), DirectorCore(3, "Own", 100, "RenderThread")), s.director.grid) // a load over 100 % is cut
        assertEquals(-1, PcState().apply(JSONObject("""{"t":"state","cpu":5}""")).frameTimeUs) // not sent: unknown
        val dev = Peripheral.parse(JSONObject("""{"devices":[{"id":"ABC123ABC123","name":"M","kind":"mouse","settings":[],"battery":72,"charging":true},{"id":"ABC123ABC124","name":"K","kind":"keyboard","settings":[]}]}"""))
        assertEquals(72 to true, dev[0].battery to dev[0].charging)
        assertNull(dev[1].battery)
    }

    @Test fun dpi_steps_are_only_values_the_device_takes_plus_its_own() {
        fun mouse(dpi: Int, min: Int, max: Int, step: Int) = Peripheral("ABC123ABC123", "M", "mouse", dpi, min, max, step, null, emptyList(), null, null, null, null, null, listOf("dpi"), false, false)
        assertEquals(listOf(400, 800, 1600, 3200), dpiStages(mouse(800, 100, 26000, 50)))
        assertEquals(listOf(400, 800, 1250, 1600), dpiStages(mouse(1250, 400, 1600, 50))) // 3200 is over its maximum; its own value added
        assertEquals(listOf(400, 800, 1600), dpiStages(mouse(800, 100, 26000, 300))) // 800 and 3200 aren't steps of 300 from 100: only its own 800
    }

    @Test fun the_terminal_shows_the_time_left_before_the_pc_closes_it() {
        assertEquals("Not elevated", terminalLabel(StringsXml.en, false, 0))
        assertEquals("Ends in 5 min", terminalLabel(StringsXml.en, true, TERMINAL_IDLE_MS))
        assertEquals("Ends in 4 min", terminalLabel(StringsXml.en, true, 4 * 60_000L)) // exactly 4 min
        assertEquals("Ends in 2 min", terminalLabel(StringsXml.en, true, 60_001))
        assertEquals("Ends in 59 s", terminalLabel(StringsXml.en, true, 59_000))
        assertEquals("Ends in 0 s", terminalLabel(StringsXml.en, true, -5_000))
    }

    @Test fun the_options_take_the_pc_s_names_and_keep_the_app_s_copy_only_for_what_it_didn_t_send() {
        assertNull(Options.parse(JSONObject("""{"t":"hello","pc":"PC"}"""))) // an older PC: the app's copy stays
        val texts = Options.parse(JSONObject("""{"t":"hello","optionTexts":[
            {"key":"wifiLowLatency","group":"Network and audio","name":"Wi-Fi without scans (PC)","help":"From the PC."},
            {"key":"notAnOption","group":"X","name":"Injected","help":"No."},
            {"key":"cStatesOff","group":"CPU","name":"","help":"empty name"}]}"""))!!
        assertEquals(Options.FALLBACK.map { it.key }, texts.map { it.key }) // the app's keys and order, nothing added
        assertEquals("Wi-Fi without scans (PC)", texts.single { it.key == "wifiLowLatency" }.name)
        assertEquals("From the PC.", texts.single { it.key == "wifiLowLatency" }.help)
        assertEquals("Disable processor idle states", texts.single { it.key == "cStatesOff" }.name) // an empty name keeps the app's
        assertEquals("No updates while you play", texts.single { it.key == "stopWindowsUpdate" }.name) // not sent: the app's
        assertFalse(texts.any { it.name == "Injected" })
        assertEquals(Replies.text(StringsXml.en, "device-dock-battery").contains("battery"), true)
    }
}
