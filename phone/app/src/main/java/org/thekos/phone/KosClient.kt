package org.thekos.phone

import org.json.JSONException
import org.json.JSONObject
import java.io.BufferedReader
import java.io.InputStreamReader
import java.net.InetSocketAddress
import java.net.Socket
import java.net.SocketException
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import java.util.concurrent.CompletableFuture
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.Executors
import java.util.concurrent.TimeUnit
import java.util.concurrent.TimeoutException
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicInteger
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLSocket
import javax.net.ssl.X509TrustManager

/**
 * Trusts exactly one certificate: the PC's, whose SHA-256 came in the QR code. Anything else (another PC, a machine in the middle)
 * fails the TLS handshake. No certificate authority and no host name are involved.
 */
class PinnedTrust(private val fingerprint: String) : X509TrustManager {
    /** The other end showed another certificate. */
    @Volatile var stranger = false; private set

    override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) {
        val leaf = chain?.firstOrNull() ?: throw CertificateException("No certificate")
        val seen = sha256Hex(leaf.encoded)
        if (!MessageDigest.isEqual(seen.toByteArray(), fingerprint.uppercase().toByteArray())) {
            stranger = true
            throw CertificateException("Not the paired PC's certificate")
        }
    }

    override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) = throw CertificateException("Not a server")
    override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()

    companion object {
        fun sha256Hex(bytes: ByteArray): String = MessageDigest.getInstance("SHA-256").digest(bytes).joinToString("") { "%02X".format(it) }
    }
}

/**
 * Addresses that showed another certificate, left alone for two minutes: another KOS PC counts each refused handshake against this phone,
 * and blocks it at five in five minutes.
 */
class Strangers(private val now: () -> Long = { System.nanoTime() / 1_000_000 }) {
    private val seen = ConcurrentHashMap<String, Long>()
    fun add(host: String) { seen[host] = now() }
    fun has(host: String) = seen[host]?.let { now() - it < 120_000 } == true
    fun clear() = seen.clear()
}

/** Why the connection ended: [Refused] = the PC said no (the error tells why); [Lost] = the network or the PC went away. */
enum class Ended { Refused, Lost, Closed }

/** Only the PC saying it no longer knows this phone (revoked, or 30 days unused) ends the pairing; silence never does. */
fun pairingEnded(how: Ended, error: String?) = how == Ended.Refused && (error == "expired" || error == "auth")

/**
 * One TLS connection to KOS Engine (docs/phone-api.md): one JSON object per line, kept open while the app is in front. Pure JVM (tested
 * against a fake server); its listener is called on the reading thread.
 */
class KosClient(
    private val fingerprint: String, private val listener: Listener, private val connectTimeoutMs: Int = 3000,
    /** Once signed in, a ping this often: the PC closes a connection silent for 45 s. */
    private val pingMs: Long = 15_000,
    private val strangers: Strangers = Strangers(),
    /** The background connection for the PC's panel: the PC asks whether it is there, so it sets no timer of its own. */
    private val link: Boolean = false,
) {
    interface Listener {
        fun onPaired(id: String, token: String) {}
        fun onHello(pcName: String) {}
        /** The version, MAC and power switch the PC sent with "hello" (before [onHello]); a version 1 PC sends none of them. */
        fun onPcInfo(info: PcInfo) {}
        /** The options' texts the PC sent with "hello" (before [onHello]); not called by a PC too old to send them. */
        fun onOptionTexts(texts: List<OptionText>) {}
        fun onState(state: PcState) {}
        /** The Stream Deck's buttons (on sign-in and when the PC's toolbox changes them). */
        fun onDeck(deck: List<DeckItem>) {}
        /** The peripherals: all of them ([partial] false, the answer to [devices]) or the one just changed. */
        fun onDevices(devices: List<Peripheral>, partial: Boolean) {}
        /** Terminal output as it comes, and the terminal's end ("closed", "idle", "off", "exited", "disconnected"). */
        fun onTermOut(text: String) {}
        fun onTermEnd(why: String) {}
        /** The answer to request [n] ("gamemode", "profile", "ping") after [ms] milliseconds (sent to answered). */
        fun onReply(n: Int, what: String, ok: Boolean, error: String?, ms: Long) {}
        fun onEnded(how: Ended, error: String?) {}
        // protocol version 4
        /** The PC's panel was turned on or off in its toolbox. */
        fun onPanel(on: Boolean) {}
        /** The PC asked whether the background connection is there (answered already). */
        fun onPing() {}
        fun onAsk(ask: PanelAsk) {}
        // protocol version 5, on the background connection: a transfer's lines ([what] "l-file", "l-data", "l-got", "l-stop")
        fun onMove(what: String, m: JSONObject) {}
        // protocol version 2
        fun onGames(games: List<Game>) {}
        /** A game's cover (JPEG), or a null image when the PC's answer isn't one. */
        fun onCover(id: String, image: ByteArray?) {}
        fun onAudio(audio: Audio) {}
        /** Gamemode turned off: the session's summary (sent unprompted, only while the app is connected). */
        fun onSession(summary: SessionSummary) {}
        /** The screenshot asked for, or null when the PC's answer isn't a JPEG. */
        fun onShot(shot: Shot?) {}
    }

    @Volatile private var socket: SSLSocket? = null
    /** Sockets still connecting or in the handshake: [close] ends them too. */
    private val opening: MutableSet<Socket> = ConcurrentHashMap.newKeySet()
    private val next = AtomicInteger(1)
    private val sent = ConcurrentHashMap<Int, Pair<Long, String>>()
    private val closed = AtomicBoolean(false)
    private var signedIn = false
    @Volatile var state = PcState(); private set
    /** The PC's protocol version from "hello": a version 1 PC disconnects a phone that sends it an action it doesn't know. */
    @Volatile var version = 1; private set

    /**
     * Connects to the first of [hosts] that answers on [port], with the pinned certificate; when none does, to wherever a [search] of
     * [places] finds the PC. Returns its address. Blocking; nothing but the TLS handshake is sent before the certificate is checked.
     */
    fun reach(hosts: List<String>, port: Int, places: () -> List<Place>, onSearch: () -> Unit = {}): String = try {
        connect(hosts, port)
    } catch (e: Exception) {
        val where = if (closed.get()) emptyList() else places()
        if (where.isEmpty()) throw e
        onSearch()
        search(where, port) ?: throw e
    }

    /** Connects to the first of [hosts] that answers on [port], with the pinned certificate; returns that host. Blocking. */
    fun connect(hosts: List<String>, port: Int): String {
        var last: Exception? = null
        for ((i, host) in hosts.withIndex()) {
            if (!isLocal(host) || strangers.has(host)) continue // the local network only, whatever is saved
            try {
                adopt(open(host, port, if (i == 0) connectTimeoutMs else minOf(connectTimeoutMs, 1000))) // the first one answered last time
                return host
            } catch (e: Exception) {
                last = e
            }
        }
        throw last ?: IllegalArgumentException("No local address to connect to")
    }

    /**
     * Looks for the PC at every one of [places], many at once: the one whose certificate is the pinned one is connected and its address
     * returned; null when none is. Anything else that answers on [port] fails the handshake and gets nothing.
     */
    fun search(places: List<Place>, port: Int, connectMs: Int = 700, deadlineMs: Long = 10_000): String? {
        val local = places.filter { isLocal(it.host) && !strangers.has(it.host) }
        if (local.isEmpty()) return null
        val found = CompletableFuture<Pair<String, SSLSocket>?>()
        val left = AtomicInteger(local.size)
        val pool = Executors.newFixedThreadPool(minOf(PARALLEL, local.size)) { Thread(it, "kos-search").apply { isDaemon = true } }
        try {
            for (p in local) pool.execute {
                try {
                    if (!found.isDone) open(p.host, port, connectMs, p.bind).let { if (!found.complete(p.host to it)) it.close() }
                } catch (_: Exception) {
                    // nobody there, or not this PC
                }
                if (left.decrementAndGet() == 0) found.complete(null)
            }
            val pc = try { found.get(deadlineMs, TimeUnit.MILLISECONDS) } catch (_: TimeoutException) { if (found.complete(null)) null else found.get() }
            pc?.let { adopt(it.second) }
            return pc?.first
        } finally {
            pool.shutdownNow()
            abortOpening()
        }
    }

    /** One TLS connection to [host], its certificate checked. It ends within [connectMs] and [HANDSHAKE_MS] whatever the other end does (silent, or a byte now and then). */
    private fun open(host: String, port: Int, connectMs: Int, bind: (Socket) -> Unit = {}): SSLSocket {
        val plain = Socket()
        opening.add(plain)
        val limit = watchdog.schedule({ try { plain.close() } catch (_: Exception) { } }, connectMs + HANDSHAKE_MS.toLong(), TimeUnit.MILLISECONDS) // already closed
        val trust = PinnedTrust(fingerprint)
        try {
            if (closed.get()) throw SocketException("Closed")
            bind(plain)
            plain.tcpNoDelay = true // a press answers in one round trip
            plain.connect(InetSocketAddress(host, port), connectMs)
            val context = SSLContext.getInstance("TLS").apply { init(null, arrayOf(trust), SecureRandom()) }
            val ssl = context.socketFactory.createSocket(plain, host, port, true) as SSLSocket
            ssl.enabledProtocols = ssl.supportedProtocols.filter { it == "TLSv1.3" || it == "TLSv1.2" }.toTypedArray()
            ssl.soTimeout = HANDSHAKE_MS
            ssl.startHandshake()
            ssl.soTimeout = if (link) LINK_SILENCE_MS else 45_000 // the PC sends a line at least once per ping (pong) and the readings every second while they change
            return ssl
        } catch (e: Exception) {
            if (trust.stranger) strangers.add(host)
            try { plain.close() } catch (_: Exception) { } // already closed
            throw e
        } finally {
            limit.cancel(false)
            opening.remove(plain)
        }
    }

    /** The connection to use from now on; closed at once when [close] came first. */
    private fun adopt(ssl: SSLSocket) {
        socket = ssl
        if (closed.get()) { ssl.close(); throw SocketException("Closed") }
    }

    private fun abortOpening() { for (s in opening) try { s.close() } catch (_: Exception) { } } // already closed

    fun pair(code: String, name: String) = start(Requests.pair(take(), code, name))
    fun auth(id: String, token: String) = start(Requests.auth(take(), id, token, link))

    /** Gamemode on or off; returns the request's number (its answer comes to [Listener.onReply]). */
    fun gamemode(on: Boolean): Int = take().also { send(Requests.gamemode(it, on)) }
    fun profile(index: Int): Int = take().also { send(Requests.profile(it, index)) }
    fun ping(): Int = take().also { send(Requests.ping(it)) }
    fun deck(id: String, hold: Boolean): Int = take().also { send(Requests.deck(it, id, hold)) }
    fun option(key: String, value: Int): Int = take().also { send(Requests.option(it, key, value)) }
    fun devices(): Int = take().also { send(Requests.devices(it)) }
    fun device(id: String, key: String, value: Int, color: Int? = null): Int = take().also { send(Requests.device(it, id, key, value, color)) }
    fun termOpen(pin: String): Int = take().also { send(Requests.termOpen(it, pin)) }
    /** -1 when the line is too long to send. */
    fun termIn(text: String): Int { val n = take(); val m = Requests.termIn(n, text) ?: return -1; send(m); return n }
    fun termClose(): Int = take().also { send(Requests.termClose(it)) }

    /** A line of the background connection ([PanelMirror], [PanelAsk.done]). */
    fun line(m: JSONObject) = send(m)

    // protocol version 2: -1 (nothing sent) to a version 1 PC, or when the line wouldn't fit
    fun games(): Int = v2 { Requests.games(it) }
    fun cover(id: String): Int = v2 { Requests.cover(it, id) }
    fun play(id: String): Int = v2 { Requests.play(it, id) }
    fun power(action: String): Int = v2 { Requests.power(it, action) }
    fun audio(): Int = v2 { Requests.audio(it) }
    fun volume(value: Int, app: String? = null): Int = v2 { Requests.volume(it, value, app) }
    fun mute(on: Boolean, app: String? = null): Int = v2 { Requests.mute(it, on, app) }
    fun output(id: String): Int = v2 { Requests.output(it, id) }
    fun media(key: String): Int = v2 { Requests.media(it, key) }
    fun shot(): Int = v2 { Requests.shot(it) }
    fun clip(): Int = v2 { Requests.clip(it) }

    /** Protocol version 3: the couch field's whole text (cleaned); -1 (nothing sent) to an older PC. */
    fun type(text: String, enter: Boolean): Int = if (version < 3) -1 else v2 { Requests.type(it, text, enter) }

    private fun v2(line: (Int) -> JSONObject?): Int {
        if (version < 2) return -1
        val n = take()
        send(line(n) ?: return -1)
        return n
    }

    fun close() {
        if (closed.getAndSet(true)) return
        abortOpening()
        try { socket?.close() } catch (_: Exception) { } // already closed by the PC
        listener.onEnded(Ended.Closed, null)
    }

    private fun take() = next.getAndIncrement()

    private fun start(first: JSONObject) {
        send(first)
        Thread({ read() }, "kos-read").apply { isDaemon = true }.start()
    }

    @Synchronized private fun send(m: JSONObject) {
        val s = socket ?: throw IllegalStateException("Not connected")
        if (m.has("n")) sent[m.getInt("n")] = System.nanoTime() to m.getString("t")
        s.outputStream.write((m.toString() + "\n").toByteArray(Charsets.UTF_8))
        s.outputStream.flush()
    }

    /** One connection the whole time the app is in front: a ping keeps it open while nothing else is sent; ends with the connection. */
    private fun keepAlive() = Thread({
        try {
            while (!closed.get()) {
                Thread.sleep(pingMs)
                if (!closed.get()) ping()
            }
        } catch (_: Exception) {
            // closed meanwhile: the reading thread reports it
        }
    }, "kos-ping").apply { isDaemon = true }.start()

    private fun read() {
        var refusal: String? = null
        try {
            val reader = BufferedReader(InputStreamReader(socket!!.inputStream, Charsets.UTF_8))
            while (!closed.get()) {
                val line = reader.readLine() ?: break
                if (line.length > MAX_LINE) break
                val m = try { JSONObject(line) } catch (_: JSONException) { break } // not the PC's protocol
                val n = if (m.has("n")) m.optInt("n") else -1
                val request = sent.remove(n)
                val ms = request?.let { (System.nanoTime() - it.first) / 1_000_000 } ?: -1
                val what = request?.second ?: ""
                when (m.optString("t")) {
                    "paired" -> listener.onPaired(m.optString("id"), m.optString("token"))
                    "hello" -> {
                        if (!signedIn && !link) keepAlive()
                        signedIn = true
                        Options.parse(m)?.let { listener.onOptionTexts(it) }
                        val info = PcInfo.parse(m)
                        version = info.version
                        listener.onPcInfo(info)
                        listener.onHello(m.optString("pc").take(64))
                    }
                    "state" -> { state = state.apply(m); listener.onState(state) }
                    "deck" -> listener.onDeck(Deck.parse(m))
                    "devices" -> listener.onDevices(Peripheral.parse(m), false)
                    "device" -> listener.onDevices(Peripheral.parse(m), true)
                    "term-out" -> listener.onTermOut(m.optString("text"))
                    "term-end" -> listener.onTermEnd(m.optString("error"))
                    "ok" -> listener.onReply(n, what, true, null, ms)
                    "error" -> if (signedIn) {
                        // the PC's field is gone: closed here too, or the next "state" line (only what changed) would keep it open
                        if (what == "type" && m.optString("error") == "type-closed" && state.typing) { state = state.copy(typing = false); listener.onState(state) }
                        listener.onReply(n, what, false, m.optString("error"), ms)
                    } else refusal = m.optString("error")
                    "pong" -> {}
                    "games" -> listener.onGames(Games.parse(m))
                    "cover" -> Games.cover(m).let { listener.onCover(it?.first ?: m.optString("id"), it?.second) }
                    "audio" -> listener.onAudio(Audio.parse(m))
                    "session" -> listener.onSession(SessionSummary.parse(m))
                    "shot" -> listener.onShot(Shot.parse(m))
                    "panel" -> listener.onPanel(flag(m, "panel"))
                    "ping" -> if (link) { send(JSONObject().put("t", "pong")); listener.onPing() }
                    "l-file", "l-data", "l-got", "l-stop" -> if (link) listener.onMove(m.optString("t"), m)
                    else -> if (link) PanelAsk.parse(m)?.let { listener.onAsk(it) }
                }
            }
        } catch (_: Exception) {
            // the network or the PC went away: reported below as Lost
        }
        if (closed.getAndSet(true)) return
        try { socket?.close() } catch (_: Exception) { } // already closed
        listener.onEnded(if (refusal != null) Ended.Refused else Ended.Lost, refusal)
    }

    companion object {
        /** The longest line read: a screenshot (700 KB of JPEG in base64, with the PC's JSON escaping of "+") fits, so does a full Stream Deck. */
        const val MAX_LINE = 1536 * 1024
        /** The whole TLS handshake; and the addresses a search tries at the same time. */
        private const val HANDSHAKE_MS = 5000
        private const val PARALLEL = 64
        /** The PC asks once a minute; silent this long, it is gone. */
        private const val LINK_SILENCE_MS = 200_000
        private val watchdog = Executors.newSingleThreadScheduledExecutor { Thread(it, "kos-limit").apply { isDaemon = true } }

        /** Loopback (the tests' PC) or a private address, as an IPv4 literal: never a name, never the internet. */
        private fun isLocal(host: String) = PairLink.isPrivateIpv4(host) || LOOPBACK.matches(host)
        private val LOOPBACK = Regex("""127\.0\.0\.[1-9]""")
    }
}
