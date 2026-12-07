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

        @BeforeClass @JvmStatic fun certificate() {
            dir = File(System.getProperty("java.io.tmpdir"), "kos-phone-test-" + System.nanoTime()).apply { mkdirs() }
            val store = File(dir, "test.p12")
            val keytool = File(System.getProperty("java.home"), "bin/" + if (System.getProperty("os.name").orEmpty().startsWith("Windows")) "keytool.exe" else "keytool")
            val p = ProcessBuilder(keytool.path, "-genkeypair", "-alias", "kos", "-keyalg", "EC", "-groupname", "secp256r1", "-sigalg", "SHA256withECDSA",
                "-dname", "CN=KOS test", "-validity", "2", "-storetype", "PKCS12", "-keystore", store.path, "-storepass", "testpass", "-keypass", "testpass")
                .redirectErrorStream(true).start()
            p.inputStream.readBytes()
            assertEquals(0, p.waitFor())
            val ks = KeyStore.getInstance("PKCS12").apply { FileInputStream(store).use { load(it, "testpass".toCharArray()) } }
            fingerprint = PinnedTrust.sha256Hex((ks.getCertificate("kos") as X509Certificate).encoded)
            val kmf = KeyManagerFactory.getInstance(KeyManagerFactory.getDefaultAlgorithm()).apply { init(ks, "testpass".toCharArray()) }
            context = SSLContext.getInstance("TLS").apply { init(kmf.keyManagers, null, null) }
        }

        @AfterClass @JvmStatic fun cleanup() { dir.deleteRecursively() }
    }

    /** One connection: [script] gets each line the app sends and returns the lines to answer (null, or a last line "CLOSE", closes). */
    private class FakePc(private val idleMs: Int = 0, script: (JSONObject) -> List<String>?) : AutoCloseable {
        val server = context.serverSocketFactory.createServerSocket(0, 1, InetAddress.getLoopbackAddress()) as SSLServerSocket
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
}
