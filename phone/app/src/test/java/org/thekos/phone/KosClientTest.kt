package org.thekos.phone

import org.json.JSONObject
import org.junit.AfterClass
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.BeforeClass
import org.junit.Test
import java.io.File
import java.io.FileInputStream
import java.net.InetAddress
import java.security.KeyStore
import java.security.cert.X509Certificate
import java.util.concurrent.CountDownLatch
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit
import javax.net.ssl.KeyManagerFactory
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLServerSocket

/**
 * The client against a fake KOS Engine on loopback: a real TLS server with a test certificate made by the JDK's keytool, speaking the
 * phone API's lines. Pairing, signing in, the readings, gamemode's round trip, a refusal, and a server with another certificate refused.
 */
class KosClientTest {
    companion object {
        private lateinit var dir: File
        private lateinit var context: SSLContext
        private lateinit var fingerprint: String

        /** Another device's: the same kind of certificate, not the pinned one. */
        private lateinit var stranger: SSLContext

        @BeforeClass @JvmStatic fun certificates() {
            dir = File(System.getProperty("java.io.tmpdir"), "kos-phone-test-" + System.nanoTime()).apply { mkdirs() }
            stranger = make("other").first
            make("test").let { (made, print) -> context = made; fingerprint = print }
        }

        private fun make(name: String): Pair<SSLContext, String> {
            val store = File(dir, "$name.p12")
            val keytool = File(System.getProperty("java.home"), "bin/" + if (System.getProperty("os.name").orEmpty().startsWith("Windows")) "keytool.exe" else "keytool")
            val p = ProcessBuilder(keytool.path, "-genkeypair", "-alias", "kos", "-keyalg", "EC", "-groupname", "secp256r1", "-sigalg", "SHA256withECDSA",
                "-dname", "CN=KOS test", "-validity", "2", "-storetype", "PKCS12", "-keystore", store.path, "-storepass", "testpass", "-keypass", "testpass")
                .redirectErrorStream(true).start()
            p.inputStream.readBytes()
            assertEquals(0, p.waitFor())
            val ks = KeyStore.getInstance("PKCS12").apply { FileInputStream(store).use { load(it, "testpass".toCharArray()) } }
            val print = PinnedTrust.sha256Hex((ks.getCertificate("kos") as X509Certificate).encoded)
            val kmf = KeyManagerFactory.getInstance(KeyManagerFactory.getDefaultAlgorithm()).apply { init(ks, "testpass".toCharArray()) }
            return SSLContext.getInstance("TLS").apply { init(kmf.keyManagers, null, null) } to print
        }

        @AfterClass @JvmStatic fun cleanup() { dir.deleteRecursively() }
    }

    /** One connection: [script] gets each line the app sends and returns the lines to answer (null, or a last line "CLOSE", closes). */
    private class FakePc(private val idleMs: Int = 0, address: String = "127.0.0.1", port: Int = 0, with: SSLContext = context, script: (JSONObject) -> List<String>?) : AutoCloseable {
        val server = with.serverSocketFactory.createServerSocket(port, 1, InetAddress.getByName(address)) as SSLServerSocket
        val received = LinkedBlockingQueue<JSONObject>()
        val port get() = server.localPort
        private val thread = Thread {
            try {
                server.accept().use { s ->
                    s.soTimeout = idleMs // like the PC: a connection silent this long is closed (0: never)
                    val reader = s.getInputStream().bufferedReader()
                    val out = s.getOutputStream()
                    while (true) {
                        val m = JSONObject(reader.readLine() ?: break)
                        received.add(m)
                        val answer = script(m) ?: break
                        for (line in answer.filter { it != "CLOSE" }) out.write((line + "\n").toByteArray())
                        out.flush()
                        if (answer.lastOrNull() == "CLOSE") break
                    }
                }
            } catch (_: Exception) {
                // the client went away or refused the certificate
            }
        }.apply { isDaemon = true; start() }

        override fun close() { server.close(); thread.join(2000) }
    }

    private class Recorder : KosClient.Listener {
        val events = LinkedBlockingQueue<String>()
        @Volatile var lastState = PcState()
        @Volatile var ended: Pair<Ended, String?>? = null
        val done = CountDownLatch(1)
        override fun onPaired(id: String, token: String) { events.add("paired $id $token") }
        override fun onHello(pcName: String) { events.add("hello $pcName") }
        override fun onState(state: PcState) { lastState = state; events.add("state") }
        override fun onReply(n: Int, what: String, ok: Boolean, error: String?, ms: Long) { events.add("reply $what $ok ${error ?: ""} ${if (ms >= 0) "timed" else "untimed"}") }
        @Volatile var deck: List<DeckItem> = emptyList()
        override fun onDeck(deck: List<DeckItem>) { this.deck = deck; events.add("deck ${deck.size}") }
        override fun onEnded(how: Ended, error: String?) { ended = how to error; done.countDown() }
        fun next(): String = events.poll(5, TimeUnit.SECONDS) ?: fail("no event").let { "" }
    }

    @Test fun pairs_then_gets_the_readings_and_changes_only_what_a_state_line_holds() {
        FakePc { m ->
            when (m.getString("t")) {
                "pair" -> listOf("""{"t":"paired","n":${m.getInt("n")},"id":"dev1","token":"tok1"}""", """{"t":"hello","n":${m.getInt("n")},"v":1,"pc":"GAMING-PC"}""",
                    """{"t":"state","cpu":12,"gpuTemp":61,"fps":144,"gamemode":false,"profile":0,"profiles":["Default","Gaming"],"game":""}""",
                    """{"t":"state","cpu":50}""")
                else -> null
            }
        }.use { pc ->
            val r = Recorder()
            val client = KosClient(fingerprint, r)
            assertEquals("127.0.0.1", client.connect(listOf("127.0.0.1"), pc.port))
            client.pair("abcdefghijklmnopqrstuv", "Pixel 8")
            assertEquals("paired dev1 tok1", r.next())
            assertEquals("hello GAMING-PC", r.next())
            assertEquals("state", r.next())
            assertEquals("state", r.next())
            assertEquals(50, r.lastState.cpu)
            assertEquals(61, r.lastState.gpuTemp) // kept from the first line
            assertEquals(listOf("Default", "Gaming"), r.lastState.profiles)
            val sent = pc.received.poll(5, TimeUnit.SECONDS)!!
            assertEquals("pair", sent.getString("t"))
            assertEquals("Pixel 8", sent.getString("name"))
            client.close()
        }
    }

    /** The background connection: it signs in as such, answers the PC's "still there?", passes on only what the PC may ask, sends no ping. */
    @Test fun the_background_connection_answers_the_PC_and_sets_no_timer() {
        FakePc { m ->
            when (m.getString("t")) {
                "auth" -> listOf("""{"t":"hello","n":${m.getInt("n")},"v":4,"pc":"PC","panel":true}""", """{"t":"ping"}""", """{"t":"l-install","n":1}""", """{"t":"l-ring","n":2,"on":true}""", """{"t":"panel","panel":false}""")
                else -> emptyList()
            }
        }.use { pc ->
            val heard = LinkedBlockingQueue<String>()
            val client = KosClient(fingerprint, object : KosClient.Listener {
                override fun onPcInfo(info: PcInfo) { heard.add("panel ${info.panel}") }
                override fun onPing() { heard.add("ping") }
                override fun onAsk(ask: PanelAsk) { heard.add("${ask.what} ${ask.n} ${ask.on}") }
                override fun onPanel(on: Boolean) { heard.add("panel $on") }
            }, pingMs = 50, link = true)
            client.connect(listOf("127.0.0.1"), pc.port)
            client.auth("dev1", "tok1")
            assertEquals(listOf("panel true", "ping", "l-ring 2 true", "panel false"), (1..4).map { heard.poll(5, TimeUnit.SECONDS) })
            assertTrue(pc.received.poll(5, TimeUnit.SECONDS)!!.getBoolean("link"))
            assertEquals("pong", pc.received.poll(5, TimeUnit.SECONDS)!!.getString("t"))
            assertNull(pc.received.poll(400, TimeUnit.MILLISECONDS)) // eight pings' time: none
            client.close()
        }
    }

    /** The app's own connection to a PC with the panel: what isn't for it is ignored. */
    @Test fun the_app_s_connection_ignores_the_panel_s_lines() {
        FakePc { m ->
            if (m.getString("t") == "auth") listOf("""{"t":"hello","n":${m.getInt("n")},"v":4,"pc":"PC"}""", """{"t":"l-ring","n":2,"on":true}""", """{"t":"ping"}""", """{"t":"state","cpu":7}""") else emptyList()
        }.use { pc ->
            val r = Recorder()
            val client = KosClient(fingerprint, r)
            client.connect(listOf("127.0.0.1"), pc.port)
            client.auth("dev1", "tok1")
            assertEquals(listOf("hello PC", "state"), listOf(r.next(), r.next()))
            assertFalse(pc.received.poll(5, TimeUnit.SECONDS)!!.has("link"))
            assertNull(pc.received.poll(200, TimeUnit.MILLISECONDS))
            client.close()
        }
    }

    @Test fun signs_in_and_times_the_gamemode_answer() {
        FakePc { m ->
            when (m.getString("t")) {
                "auth" -> listOf("""{"t":"hello","n":${m.getInt("n")},"v":1,"pc":"PC"}""")
                "gamemode" -> listOf("""{"t":"ok","n":${m.getInt("n")}}""", """{"t":"state","gamemode":${m.getBoolean("on")}}""")
                "profile" -> listOf("""{"t":"error","n":${m.getInt("n")},"error":"profile"}""")
                else -> null
            }
        }.use { pc ->
            val r = Recorder()
            val client = KosClient(fingerprint, r)
            client.connect(listOf("127.0.0.1"), pc.port)
            client.auth("dev1", "tok1")
            assertEquals("hello PC", r.next())
            client.gamemode(true)
            assertEquals("reply gamemode true  timed", r.next())
            assertEquals("state", r.next())
            assertTrue(r.lastState.gamemode)
            client.profile(9)
            assertEquals("reply profile false profile timed", r.next())
            client.close()
        }
    }

    @Test fun a_quiet_signed_in_connection_stays_open_with_pings() {
        FakePc(idleMs = 600) { m ->
            when (m.getString("t")) {
                "auth" -> listOf("""{"t":"hello","n":${m.getInt("n")},"v":1,"pc":"PC"}""")
                "ping" -> listOf("""{"t":"pong","n":${m.getInt("n")}}""")
                else -> null
            }
        }.use { pc ->
            val r = Recorder()
            val client = KosClient(fingerprint, r, pingMs = 200)
            client.connect(listOf("127.0.0.1"), pc.port)
            client.auth("dev1", "tok1")
            assertEquals("hello PC", r.next())
            assertFalse("the PC closed the quiet connection", r.done.await(2500, TimeUnit.MILLISECONDS)) // four times the PC's limit
            assertTrue(pc.received.count { it.getString("t") == "ping" } >= 5)
            client.close()
        }
    }

    @Test fun a_refusal_before_signing_in_ends_the_connection_with_its_reason() {
        FakePc { m -> listOf("""{"t":"error","n":${m.getInt("n")},"error":"expired"}""", "CLOSE") }.use { pc ->
            val r = Recorder()
            val client = KosClient(fingerprint, r)
            client.connect(listOf("127.0.0.1"), pc.port)
            client.auth("dev1", "old")
            assertTrue(r.done.await(5, TimeUnit.SECONDS))
            assertEquals(Ended.Refused to "expired", r.ended)
        }
    }

    @Test fun a_server_with_another_certificate_is_refused() {
        FakePc { listOf() }.use { pc ->
            val r = Recorder()
            val client = KosClient("0".repeat(64), r)
            try {
                client.connect(listOf("127.0.0.1"), pc.port)
                fail("connected to a PC whose certificate isn't the pinned one")
            } catch (e: Exception) {
                assertTrue(e.toString(), e is javax.net.ssl.SSLException || e.cause is java.security.cert.CertificateException)
            }
            assertNull(r.ended)
        }
    }

    @Test fun public_addresses_and_names_are_never_tried() {
        val client = KosClient(fingerprint, Recorder(), connectTimeoutMs = 200)
        try {
            client.connect(listOf("8.8.8.8", "example.com"), 443)
            fail("connected outside the local network")
        } catch (e: IllegalArgumentException) {
            assertFalse(e.message.isNullOrEmpty())
        }
    }

    @Test fun gets_the_deck_and_presses_a_button_by_its_id_only() {
        val icon = java.util.Base64.getEncoder().encodeToString(byteArrayOf(0x89.toByte(), 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2))
        FakePc { m ->
            when (m.getString("t")) {
                "auth" -> listOf("""{"t":"hello","n":${m.getInt("n")},"v":1,"pc":"PC"}""",
                    """{"t":"deck","deck":[{"id":"aB_3","name":"Discord","icon":"$icon"},{"id":"bad id!","name":"X"},{"id":"zz","name":"Notes","icon":"R0lGODlh"}]}""",
                    """{"t":"state","running":["aB_3","../x"]}""")
                "deck" -> listOf("""{"t":"error","n":${m.getInt("n")},"error":"deck-needs-admin"}""")
                else -> null
            }
        }.use { pc ->
            val r = Recorder()
            val client = KosClient(fingerprint, r)
            client.connect(listOf("127.0.0.1"), pc.port)
            client.auth("dev1", "tok1")
            assertEquals("hello PC", r.next())
            assertEquals("deck 2", r.next()) // the button with a bad id is left out
            assertEquals(listOf("aB_3", "zz"), r.deck.map { it.id })
            assertEquals(10, r.deck[0].icon!!.size)
            assertEquals(null, r.deck[1].icon) // not a PNG: no icon, the name shows
            assertEquals("state", r.next())
            assertEquals(listOf("aB_3"), r.lastState.running)
            pc.received.poll(5, TimeUnit.SECONDS) // auth
            client.deck("aB_3", hold = true)
            assertEquals("reply deck false deck-needs-admin timed", r.next())
            val sent = pc.received.poll(5, TimeUnit.SECONDS)!!
            assertEquals(setOf("t", "n", "id", "hold"), sent.keys().asSequence().toSet())
            assertEquals("aB_3", sent.getString("id"))
            assertTrue(sent.getBoolean("hold"))
            client.close()
        }
    }

    @Test fun the_terminal_opens_with_the_pin_streams_its_output_and_ends() {
        FakePc { m ->
            val n = m.getInt("n")
            when (m.getString("t")) {
                "auth" -> listOf("""{"t":"hello","n":$n,"v":1,"pc":"PC"}""")
                "term-open" -> if (m.getString("pin") == "482916") listOf("""{"t":"ok","n":$n}""") else listOf("""{"t":"error","n":$n,"error":"term-pin"}""")
                "term-in" -> listOf("""{"t":"term-out","text":"out: ${m.getString("text")}\r\n"}""", """{"t":"ok","n":$n}""")
                "term-close" -> listOf("""{"t":"term-end","error":"closed"}""", """{"t":"ok","n":$n}""")
                else -> null
            }
        }.use { pc ->
            val r = object : KosClient.Listener {
                val events = LinkedBlockingQueue<String>()
                override fun onHello(pcName: String) { events.add("hello") }
                override fun onReply(n: Int, what: String, ok: Boolean, error: String?, ms: Long) { events.add("reply $what $ok ${error ?: ""}") }
                override fun onTermOut(text: String) { events.add("out $text") }
                override fun onTermEnd(why: String) { events.add("end $why") }
            }
            fun next() = r.events.poll(5, TimeUnit.SECONDS) ?: "none"
            val client = KosClient(fingerprint, r)
            client.connect(listOf("127.0.0.1"), pc.port)
            client.auth("dev1", "tok1")
            assertEquals("hello", next())
            client.termOpen("000000")
            assertEquals("reply term-open false term-pin", next())
            client.termOpen("482916")
            assertEquals("reply term-open true ", next())
            assertTrue(client.termIn("dir") > 0)
            assertEquals("out out: dir\r\n", next())
            assertEquals("reply term-in true ", next())
            assertEquals(-1, client.termIn("x".repeat(901))) // never sent
            client.termClose()
            assertEquals("end closed", next())
            assertEquals("reply term-close true ", next())
            client.close()
            val sent = generateSequence { pc.received.poll() }.map { it.getString("t") }.toList()
            assertEquals(listOf("auth", "term-open", "term-open", "term-in", "term-close"), sent)
        }
    }

    /** Version 2's answers as events. */
    private class V2 : KosClient.Listener {
        val events = LinkedBlockingQueue<String>()
        @Volatile var info: PcInfo? = null
        @Volatile var games: List<Game> = emptyList()
        @Volatile var audio: Audio? = null
        @Volatile var summary: SessionSummary? = null
        @Volatile var shot: Shot? = null
        @Volatile var cover: ByteArray? = null
        @Volatile var ended: Pair<Ended, String?>? = null
        override fun onPcInfo(info: PcInfo) { this.info = info; events.add("info") }
        override fun onHello(pcName: String) { events.add("hello") }
        override fun onState(state: PcState) { events.add("state ${state.gameId}") }
        override fun onReply(n: Int, what: String, ok: Boolean, error: String?, ms: Long) { events.add("reply $what $ok ${error ?: ""}") }
        override fun onGames(games: List<Game>) { this.games = games; events.add("games ${games.size}") }
        override fun onCover(id: String, image: ByteArray?) { cover = image; events.add("cover $id ${image != null}") }
        override fun onAudio(audio: Audio) { this.audio = audio; events.add("audio ${audio.volume}") }
        override fun onSession(summary: SessionSummary) { this.summary = summary; events.add("session") }
        override fun onShot(shot: Shot?) { this.shot = shot; events.add("shot ${shot != null}") }
        override fun onEnded(how: Ended, error: String?) { ended = how to error; events.add("ended $how") }
        fun next(): String = events.poll(10, TimeUnit.SECONDS) ?: "none"
    }

    private fun hello2(n: Int, power: Boolean, shot: Boolean = false) = """{"t":"hello","n":$n,"v":2,"pc":"PC","mac":"0a:1b:2c:3d:4e:5f","power":$power,"shot":$shot}"""

    @Test fun plays_a_library_game_by_its_id_and_sees_it_open() {
        FakePc { m ->
            val n = m.getInt("n")
            when (m.getString("t")) {
                "auth" -> listOf(hello2(n, false))
                "games" -> listOf("""{"t":"games","n":$n,"games":[{"id":"steam:730","name":"Counter-Strike 2","launcher":"Steam","lastPlayed":1765000000,"profile":""},{"id":"riot:valorant.live","name":"VALORANT","launcher":"Riot","lastPlayed":0,"profile":"Competitive"}]}""")
                "cover" -> if (m.getString("id") == "steam:730") listOf("""{"t":"cover","n":$n,"id":"steam:730","image":"/9j/4AAQ"}""") else listOf("""{"t":"error","n":$n,"error":"cover-none"}""")
                "play" -> if (m.getString("id") == "steam:730") listOf("""{"t":"ok","n":$n}""", """{"t":"state","gamemode":true,"gameId":"steam:730"}""")
                    else listOf("""{"t":"error","n":$n,"error":"game-unknown"}""")
                else -> null
            }
        }.use { pc ->
            val r = V2()
            val client = KosClient(fingerprint, r)
            client.connect(listOf("127.0.0.1"), pc.port)
            client.auth("dev1", "tok1")
            assertEquals("info", r.next())
            assertEquals(PcInfo(2, "0A:1B:2C:3D:4E:5F", false), r.info)
            assertEquals("hello", r.next())
            client.games()
            assertEquals("games 2", r.next())
            assertEquals("Competitive", r.games[1].profile)
            client.cover("steam:730")
            assertEquals("cover steam:730 true", r.next())
            client.cover("riot:valorant.live")
            assertEquals("reply cover false cover-none", r.next())
            client.play("gog:1")
            assertEquals("reply play false game-unknown", r.next())
            client.play("steam:730")
            assertEquals("reply play true ", r.next())
            assertEquals("state steam:730", r.next())
            client.close()
            val sent = generateSequence { pc.received.poll() }.toList()
            assertEquals(listOf("auth", "games", "cover", "cover", "play", "play"), sent.map { it.getString("t") })
            assertEquals(setOf("t", "n", "id"), sent.last().keys().asSequence().toSet()) // only the id: never a path or a command
        }
    }

    @Test fun power_is_refused_until_the_toolbox_allows_it_then_sent() {
        var allowed = false
        FakePc { m ->
            val n = m.getInt("n")
            when (m.getString("t")) {
                "auth" -> listOf(hello2(n, false))
                "power" -> if (allowed) listOf("""{"t":"ok","n":$n}""") else listOf("""{"t":"error","n":$n,"error":"power-off"}""").also { allowed = true }
                else -> null
            }
        }.use { pc ->
            val r = V2()
            val client = KosClient(fingerprint, r)
            client.connect(listOf("127.0.0.1"), pc.port)
            client.auth("dev1", "tok1")
            assertEquals("info", r.next())
            assertEquals("hello", r.next())
            client.power("lock")
            assertEquals("reply power false power-off", r.next())
            client.power("sleep")
            assertEquals("reply power true ", r.next())
            client.close()
            pc.received.poll(5, TimeUnit.SECONDS) // auth
            assertEquals("lock", pc.received.poll(5, TimeUnit.SECONDS)!!.getString("action"))
            assertEquals("sleep", pc.received.poll(5, TimeUnit.SECONDS)!!.getString("action"))
        }
    }

    @Test fun the_sound_round_trip_reads_back_after_each_change() {
        var volume = 30
        fun audio(n: Int) = """{"t":"audio","n":$n,"volume":$volume,"muted":false,"outputs":[{"id":"0123456789ab","name":"Speakers","default":true}],"apps":[{"id":"aaaaaaaaaaaa","name":"Spotify","volume":80,"muted":0}]}"""
        FakePc { m ->
            val n = m.getInt("n")
            when (m.getString("t")) {
                "auth" -> listOf(hello2(n, false))
                "audio" -> listOf(audio(n))
                "volume" -> { volume = m.getInt("value"); listOf("""{"t":"ok","n":$n}""", audio(-1)) }
                "output" -> listOf("""{"t":"error","n":$n,"error":"audio-unknown"}""")
                "media" -> listOf("""{"t":"ok","n":$n}""")
                else -> null
            }
        }.use { pc ->
            val r = V2()
            val client = KosClient(fingerprint, r)
            client.connect(listOf("127.0.0.1"), pc.port)
            client.auth("dev1", "tok1")
            assertEquals("info", r.next())
            assertEquals("hello", r.next())
            client.audio()
            assertEquals("audio 30", r.next())
            assertEquals("Spotify", r.audio!!.apps.single().name)
            client.volume(55)
            assertEquals("reply volume true ", r.next())
            assertEquals("audio 55", r.next())
            client.output("ffffffffffff")
            assertEquals("reply output false audio-unknown", r.next())
            client.media("next")
            assertEquals("reply media true ", r.next())
            client.close()
            val sent = generateSequence { pc.received.poll() }.toList().drop(1)
            assertEquals(listOf("audio", "volume", "output", "media"), sent.map { it.getString("t") })
            assertEquals(55, sent[1].getInt("value"))
            assertFalse(sent[1].has("app"))
        }
    }

    /** A 700 KB screenshot in base64 with "+" escaped as + (as .NET's JSON writer does by default): a line over 1 MB, under the cap. */
    @Test fun a_screenshot_over_a_megabyte_of_line_is_read_and_a_line_over_the_cap_ends_the_connection() {
        val image = ByteArray(Shot.MAX).also { java.util.Random(7).nextBytes(it) }
        image[0] = 0xFF.toByte(); image[1] = 0xD8.toByte(); image[2] = 0xFF.toByte()
        for (i in 3 until image.size - 2 step 36) { image[i] = 0xFB.toByte(); image[i + 1] = 0xEF.toByte(); image[i + 2] = 0xBE.toByte() } // base64 "++++"
        val escaped = java.util.Base64.getEncoder().encodeToString(image).replace("+", "\\u002B")
        val line = """{"t":"shot","n":2,"image":"$escaped","w":1600,"h":900,"file":"KOS 1.jpg"}"""
        assertTrue("the test line must be over the old 1 MB cap: ${line.length}", line.length > 1024 * 1024)
        assertTrue(line.length < 1536 * 1024) // the cap the app keeps (a literal: the test doesn't follow a change to the constant)
        FakePc { m ->
            val n = m.getInt("n")
            when (m.getString("t")) {
                "auth" -> listOf(hello2(n, false))
                "shot" -> if (n == 2) listOf(line) else listOf("""{"t":"shot","n":$n,"image":"${"A".repeat(KosClient.MAX_LINE)}"}""")
                else -> null
            }
        }.use { pc ->
            val r = V2()
            val client = KosClient(fingerprint, r)
            client.connect(listOf("127.0.0.1"), pc.port)
            client.auth("dev1", "tok1")
            assertEquals("info", r.next())
            assertEquals("hello", r.next())
            assertEquals(2, client.shot())
            assertEquals("shot true", r.next())
            assertTrue(r.shot!!.image.contentEquals(image))
            assertEquals("KOS 1.jpg", r.shot!!.file)
            client.shot()
            assertEquals("ended Lost", r.next()) // over the cap: not the PC's protocol
        }
    }

    @Test fun a_session_summary_arrives_unprompted() {
        FakePc { m ->
            when (m.getString("t")) {
                "auth" -> listOf(hello2(m.getInt("n"), true, shot = true), """{"t":"state","gamemode":false,"gameId":""}""",
                    """{"t":"session","game":"Portal 2","minutes":42,"fps":143,"low1":98,"cpuTemp":78,"gpuTemp":-1,"summary":"42 min of Portal 2."}""")
                else -> null
            }
        }.use { pc ->
            val r = V2()
            val client = KosClient(fingerprint, r)
            client.connect(listOf("127.0.0.1"), pc.port)
            client.auth("dev1", "tok1")
            assertEquals("info", r.next())
            assertTrue(r.info!!.power)
            assertTrue(r.info!!.shot) // the screenshot switch travels from hello to the listener
            assertEquals("hello", r.next())
            assertEquals("state ", r.next())
            assertEquals("session", r.next())
            assertEquals(SessionSummary("Portal 2", 42, 143, 98, 78, -1, "42 min of Portal 2."), r.summary)
            client.close()
        }
    }

    /** A version 1 PC disconnects a phone that sends an action it doesn't know: version 2's requests are never sent to it. */
    @Test fun a_version_1_pc_never_gets_a_version_2_request() {
        FakePc { m ->
            val n = m.getInt("n")
            when (m.getString("t")) {
                "auth" -> listOf("""{"t":"hello","n":$n,"v":1,"pc":"OLD"}""")
                "ping" -> listOf("""{"t":"ok","n":$n}""") // answered with ok here, so the test sees it
                else -> listOf("""{"t":"error","n":$n,"error":"unknown-action"}""", "CLOSE")
            }
        }.use { pc ->
            val r = V2()
            val client = KosClient(fingerprint, r)
            client.connect(listOf("127.0.0.1"), pc.port)
            client.auth("dev1", "tok1")
            assertEquals("info", r.next())
            assertEquals(PcInfo(1, "", false), r.info)
            assertEquals("hello", r.next())
            for (n in listOf(client.games(), client.cover("steam:730"), client.play("steam:730"), client.power("lock"), client.audio(), client.volume(5),
                client.mute(true), client.output("0123456789ab"), client.media("next"), client.shot())) assertEquals(-1, n)
            client.ping()
            assertEquals("reply ping true ", r.next())
            client.close()
            assertEquals(listOf("auth", "ping"), generateSequence { pc.received.poll() }.map { it.getString("t") }.toList())
        }
    }

    /** Typing: never sent to a version 2 PC (it would disconnect the phone). */
    @Test fun a_version_2_pc_never_gets_a_type_line() {
        FakePc { m ->
            val n = m.getInt("n")
            when (m.getString("t")) {
                "auth" -> listOf(hello2(n, false))
                "ping" -> listOf("""{"t":"ok","n":$n}""")
                else -> listOf("""{"t":"error","n":$n,"error":"unknown-action"}""", "CLOSE")
            }
        }.use { pc ->
            val r = V2()
            val client = KosClient(fingerprint, r)
            client.connect(listOf("127.0.0.1"), pc.port)
            client.auth("dev1", "tok1")
            assertEquals("info", r.next())
            assertEquals("hello", r.next())
            assertEquals(-1, client.type("hi", false))
            assertEquals(-1, client.type("hi", true))
            client.ping()
            assertEquals("reply ping true ", r.next())
            client.close()
            assertEquals(listOf("auth", "ping"), generateSequence { pc.received.poll() }.map { it.getString("t") }.toList())
        }
    }

    /** A version 3 PC gets the cleaned text; type-closed closes the field here too, and a later "state" line doesn't bring it back. */
    @Test fun types_into_the_couch_field_and_type_closed_hides_it() {
        FakePc { m ->
            val n = m.getInt("n")
            when (m.getString("t")) {
                "auth" -> listOf("""{"t":"hello","n":$n,"v":3,"pc":"PC"}""", """{"t":"state","typing":true,"typingLabel":"Search games"}""")
                "type" -> if (m.getBoolean("enter")) listOf("""{"t":"error","n":$n,"error":"type-closed"}""", """{"t":"state","cpu":5}""")
                    else listOf("""{"t":"ok","n":$n}""")
                else -> listOf("""{"t":"ok","n":$n}""")
            }
        }.use { pc ->
            val states = LinkedBlockingQueue<PcState>()
            val replies = LinkedBlockingQueue<String>()
            val client = KosClient(fingerprint, object : KosClient.Listener {
                override fun onState(state: PcState) { states.add(state) }
                override fun onReply(n: Int, what: String, ok: Boolean, error: String?, ms: Long) { replies.add("$what $ok ${error ?: ""}") }
            })
            client.connect(listOf("127.0.0.1"), pc.port)
            client.auth("dev1", "tok1")
            val open = states.poll(10, TimeUnit.SECONDS)!!
            assertTrue(open.typing)
            assertEquals("Search games", open.typingLabel)
            assertTrue(client.type("half\tlife\n", false) > 0)
            assertEquals("type true ", replies.poll(10, TimeUnit.SECONDS))
            assertTrue(client.type("half life 3", true) > 0)
            assertFalse(states.poll(10, TimeUnit.SECONDS)!!.typing) // closed by the refusal
            assertEquals("type false type-closed", replies.poll(10, TimeUnit.SECONDS))
            assertFalse(states.poll(10, TimeUnit.SECONDS)!!.typing) // the next readings keep it closed
            client.close()
            val sent = generateSequence { pc.received.poll() }.filter { it.getString("t") == "type" }.toList()
            assertEquals(listOf("halflife" to false, "half life 3" to true), sent.map { it.getString("text") to it.getBoolean("enter") })
        }
    }

    /** The router gave the PC another address: the search finds it by its certificate and the saved token signs in, no pairing. */
    @Test fun a_pc_at_another_address_is_found_and_signed_in_without_pairing() {
        FakePc(address = "127.0.0.3") { m -> if (m.getString("t") == "auth") listOf("""{"t":"hello","n":${m.getInt("n")},"v":1,"pc":"PC"}""") else null }.use { pc ->
            FakePc(address = "127.0.0.2", port = pc.port, with = stranger) { listOf() }.use { other ->
                val r = Recorder()
                val client = KosClient(fingerprint, r)
                var searching = 0
                val host = client.reach(listOf("127.0.0.4"), pc.port, { (1..9).map { Place("127.0.0.$it") } }) { searching++ }
                assertEquals("127.0.0.3", host)
                assertEquals(1, searching)
                client.auth("dev1", "tok1")
                assertEquals("hello PC", r.next())
                client.close()
                assertEquals(listOf("auth"), pc.received.map { it.getString("t") })
                assertTrue("the other device got a line", other.received.isEmpty())
            }
        }
    }

    @Test fun the_saved_address_answering_means_no_search() {
        FakePc { m -> listOf("""{"t":"hello","n":${m.getInt("n")},"v":1,"pc":"PC"}""") }.use { pc ->
            val client = KosClient(fingerprint, Recorder())
            assertEquals("127.0.0.1", client.reach(listOf("127.0.0.1"), pc.port, { fail("looked for places").let { emptyList() } }) { fail("searched") })
            client.close()
        }
    }

    /** Another device took the PC's old address, with the same port open: refused at the handshake, never sent the token. */
    @Test fun another_device_on_the_port_is_refused_and_gets_nothing() {
        FakePc(with = stranger) { listOf() }.use { other ->
            val client = KosClient(fingerprint, Recorder())
            try {
                client.reach(listOf("127.0.0.1"), other.port, { listOf(Place("127.0.0.1")) })
                fail("connected to another device")
            } catch (e: Exception) {
                assertTrue(e.toString(), e is javax.net.ssl.SSLException || e.cause is java.security.cert.CertificateException)
            }
            other.close()
            assertTrue(other.received.isEmpty())
        }
    }

    @Test fun nobody_on_the_network_ends_the_search_with_the_first_failure() {
        val port = java.net.ServerSocket(0).use { it.localPort }
        val client = KosClient(fingerprint, Recorder(), connectTimeoutMs = 300)
        assertNull(client.search((1..9).map { Place("127.0.0.$it") }, port, connectMs = 300))
        try {
            client.reach(listOf("127.0.0.1"), port, { listOf(Place("127.0.0.2")) })
            fail("connected to nobody")
        } catch (e: java.io.IOException) {
            assertFalse(e.message.isNullOrEmpty())
        }
    }

    /** A device that takes the connection and says nothing can't hold the search past its limit, and closing the app ends it at once. */
    @Test fun a_silent_device_never_holds_the_search_and_close_ends_it() {
        java.net.ServerSocket(0, 50, InetAddress.getByName("127.0.0.1")).use { silent ->
            val started = System.nanoTime()
            assertNull(KosClient(fingerprint, Recorder()).search(listOf(Place("127.0.0.1")), silent.localPort, deadlineMs = 400))
            assertTrue((System.nanoTime() - started) / 1_000_000 < 3000)

            val client = KosClient(fingerprint, Recorder())
            val done = CountDownLatch(1)
            Thread { client.search(listOf(Place("127.0.0.1")), silent.localPort, deadlineMs = 60_000); done.countDown() }.start()
            Thread.sleep(300)
            client.close()
            assertTrue("the search outlived close()", done.await(2, TimeUnit.SECONDS))
        }
    }

    /** A device on the PC's old address that sends a byte now and then: each read is in time, the whole handshake isn't, so the search still runs. */
    @Test fun a_slow_dripping_device_on_the_old_address_never_stops_the_search() {
        java.net.ServerSocket(0, 5, InetAddress.getByName("127.0.0.2")).use { drip ->
            Thread {
                try {
                    val s = drip.accept()
                    val record = byteArrayOf(0x16, 3, 3, 0x40, 0) + ByteArray(100)
                    for (x in record) { s.getOutputStream().write(x.toInt()); Thread.sleep(1000) }
                } catch (_: Exception) { } // cut off, as it should be
            }.apply { isDaemon = true }.start()
            FakePc(address = "127.0.0.3", port = drip.localPort) { null }.use { pc ->
                val client = KosClient(fingerprint, Recorder(), connectTimeoutMs = 500)
                val started = System.nanoTime()
                assertEquals("127.0.0.3", client.reach(listOf("127.0.0.2"), pc.port, { listOf(Place("127.0.0.3")) }))
                assertTrue((System.nanoTime() - started) / 1_000_000 < 9000)
                client.close()
            }
        }
    }

    /** Another KOS PC blocks a phone after five refused handshakes in five minutes: it is asked at most three times in that window. */
    @Test fun an_address_with_another_certificate_is_left_alone_for_two_minutes() {
        var now = 0L
        val strangers = Strangers { now }
        FakePc(with = stranger) { listOf() }.use { other ->
            val tried = LinkedBlockingQueue<String>()
            fun search() = KosClient(fingerprint, Recorder(), strangers = strangers).search(listOf(Place("127.0.0.1") { tried.add("x") }), other.port)
            assertNull(search())
            assertNull(search())
            assertEquals(1, tried.size)
            try { KosClient(fingerprint, Recorder(), strangers = strangers).connect(listOf("127.0.0.1"), other.port); fail("tried") } catch (_: IllegalArgumentException) { }
            now = 120_000
            assertNull(search())
            assertEquals(2, tried.size)
        }
    }

    @Test fun a_search_never_tries_a_public_address_or_a_name_and_ties_each_socket_to_its_network() {
        val tied = LinkedBlockingQueue<String>()
        val port = java.net.ServerSocket(0).use { it.localPort }
        KosClient(fingerprint, Recorder()).search(listOf("8.8.8.8", "example.com", "127.0.0.1").map { h -> Place(h) { tied.add(h) } }, port)
        assertEquals(listOf("127.0.0.1"), tied.toList())
    }

    // ---------- the shortcuts' short connection ----------
    private fun saved(port: Int) = SavedPc(listOf("127.0.0.1"), port, fingerprint, "dev1", "tok1", "PC")
    private fun hello(m: JSONObject, on: Boolean) = listOf("""{"t":"hello","n":${m.getInt("n")},"v":2,"pc":"PC"}""", """{"t":"state","cpu":5,"gamemode":$on}""")

    @Test fun a_shortcut_asks_once_and_believes_only_the_state_read_back() {
        FakePc { m ->
            when (m.getString("t")) {
                "auth" -> hello(m, false)
                // answered and other readings first: neither says gamemode is on
                "gamemode" -> listOf("""{"t":"ok","n":${m.getInt("n")}}""", """{"t":"state","cpu":6}""", """{"t":"state","gamemode":true}""")
                else -> null
            }
        }.use { pc ->
            assertEquals(QuickResult(QuickEnd.None, true, "127.0.0.1"), Quick.setGamemode(saved(pc.port), true, { emptyList() }))
            assertEquals("tok1", pc.received.poll(5, TimeUnit.SECONDS)!!.getString("token"))
            assertTrue(pc.received.poll(5, TimeUnit.SECONDS)!!.getBoolean("on"))
            assertNull(pc.received.poll(300, TimeUnit.MILLISECONDS)) // asked once, and the connection is closed
        }
    }

    @Test fun a_shortcut_sends_nothing_when_the_PC_is_already_so() {
        FakePc { m -> if (m.getString("t") == "auth") hello(m, true) else null }.use { pc ->
            assertEquals(QuickResult(QuickEnd.None, true, "127.0.0.1"), Quick.setGamemode(saved(pc.port), true, { emptyList() }))
            assertEquals("auth", pc.received.poll(5, TimeUnit.SECONDS)!!.getString("t"))
            assertNull(pc.received.poll(300, TimeUnit.MILLISECONDS))
        }
    }

    @Test fun a_shortcut_says_when_the_PC_never_confirms_or_refuses() {
        FakePc { m -> if (m.getString("t") == "auth") hello(m, false) else listOf("""{"t":"ok","n":${m.getInt("n")}}""") }.use { pc ->
            assertEquals(QuickResult(QuickEnd.NotConfirmed, false, "127.0.0.1"), Quick.setGamemode(saved(pc.port), true, { emptyList() }, deadlineMs = 1500))
        }
        FakePc { m -> if (m.getString("t") == "auth") hello(m, false) else listOf("""{"t":"error","n":${m.getInt("n")},"error":"busy"}""") }.use { pc ->
            assertEquals(QuickEnd.Refused, Quick.setGamemode(saved(pc.port), true, { emptyList() }).end)
        }
        FakePc { m -> listOf("""{"t":"error","n":${m.getInt("n")},"error":"expired"}""", "CLOSE") }.use { pc ->
            assertEquals(QuickResult(QuickEnd.Removed, null, "127.0.0.1"), Quick.setGamemode(saved(pc.port), true, { emptyList() }))
        }
    }

    @Test fun a_shortcut_gives_up_on_a_PC_that_is_off_or_silent() {
        val port = java.net.ServerSocket(0).use { it.localPort }
        assertEquals(QuickResult(QuickEnd.NoAnswer), Quick.setGamemode(saved(port), true, { emptyList() }))
        FakePc { listOf() }.use { pc -> // signs in, then nothing
            val started = System.nanoTime()
            assertEquals(QuickResult(QuickEnd.NoAnswer, null, "127.0.0.1"), Quick.setGamemode(saved(pc.port), true, { emptyList() }, deadlineMs = 1500))
            assertTrue((System.nanoTime() - started) / 1_000_000 < 4000)
        }
        FakePc(with = stranger) { listOf() }.use { other ->
            assertEquals(QuickResult(QuickEnd.NoAnswer), Quick.setGamemode(saved(other.port), true, { emptyList() }))
            assertTrue(other.received.isEmpty()) // another PC gets no token
        }
    }

    /** Something on the PC's address takes the connection and says nothing: the handshake alone would wait 5 s. */
    @Test fun a_shortcut_s_time_limit_also_ends_the_connecting() {
        java.net.ServerSocket(0, 1, InetAddress.getByName("127.0.0.1")).use { mute ->
            val started = System.nanoTime()
            assertEquals(QuickResult(QuickEnd.NoAnswer), Quick.setGamemode(saved(mute.localPort), true, { emptyList() }, deadlineMs = 800))
            assertTrue((System.nanoTime() - started) / 1_000_000 < 3500)
        }
    }

    @Test fun only_the_last_tap_speaks_with_its_time_and_not_for_long() {
        val r = StringsXml.en
        fun says(action: String?, last: LastTap?, working: Set<String> = emptySet(), paired: Boolean = true, mac: Boolean = true, now: Long = 1000) =
            Quick.words(r, paired, mac, working, last, action, now) { "at $it" }
        val woke = LastTap(Quick.WAKE, QuickEnd.WakeSent, 900)
        // the PC was off: gamemode got no answer, then Wake PC was tapped: the widget says what Wake did
        assertEquals(r.s(R.string.quick_wake_sent) + " · at 900", says(null, woke))
        assertEquals(r.s(R.string.quick_wake_sent) + " · at 900", says(Quick.WAKE, woke))
        assertNull(says(Quick.GAMEMODE, woke))
        assertEquals(r.s(R.string.link_connecting), says(null, woke, working = setOf(Quick.GAMEMODE)))
        assertEquals(r.s(R.string.link_connecting), says(Quick.GAMEMODE, woke, working = setOf(Quick.GAMEMODE)))
        assertNull(says(null, woke, now = 901 + Quick.SAID_MS))
        assertNull(says(null, LastTap(Quick.GAMEMODE, QuickEnd.None, 900)))
        assertEquals(r.s(R.string.quick_no_mac), says(Quick.WAKE, null, mac = false))
        assertNull(says(Quick.GAMEMODE, null, mac = false))
        assertEquals(r.s(R.string.quick_not_paired), says(null, woke, paired = false))
    }

    @Test fun every_end_of_a_tap_has_words_except_the_one_that_worked() {
        for (e in QuickEnd.entries) assertEquals(e.name, e == QuickEnd.None, Quick.text(StringsXml.en, e) == null)
    }
}
