package org.thekos.phone

import android.content.ContentValues
import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.os.Build
import android.os.Environment
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.provider.MediaStore
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap

/** The paired PC, kept in the app's private storage only (no backup: see the manifest); [mac] from "hello", for Wake-on-LAN ("" none). */
data class SavedPc(val hosts: List<String>, val port: Int, val fingerprint: String, val id: String, val token: String, val name: String, val mac: String = "") {
    /** With [host], where the PC just answered, first; the older ones stay behind it, at most four in all. */
    fun answeredAt(host: String) = copy(hosts = (listOf(host) + hosts).distinct().take(4))
}

object Saved {
    private const val FILE = "pc"

    fun load(context: Context): SavedPc? {
        val p = context.getSharedPreferences(FILE, Context.MODE_PRIVATE)
        val id = p.getString("id", null) ?: return null
        return SavedPc(
            hosts = p.getString("hosts", "")!!.split(',').filter { PairLink.isPrivateIpv4(it) },
            port = p.getInt("port", 0), fingerprint = p.getString("fp", "")!!, id = id,
            token = p.getString("token", "")!!, name = p.getString("name", "PC")!!,
            mac = p.getString("mac", "")!!.takeIf { WakeOnLan.parseMac(it) != null } ?: "",
        )
    }

    fun save(context: Context, pc: SavedPc) = context.getSharedPreferences(FILE, Context.MODE_PRIVATE).edit()
        .putString("hosts", pc.hosts.joinToString(",")).putInt("port", pc.port).putString("fp", pc.fingerprint)
        .putString("id", pc.id).putString("token", pc.token).putString("name", pc.name).putString("mac", pc.mac).commit()

    fun forget(context: Context) = context.getSharedPreferences(FILE, Context.MODE_PRIVATE).edit().clear().commit()
}

enum class Link { Off, Connecting, Online, Retrying, Searching }

/** Why there is no PC on screen: no answer from it on this network, or the phone is on no Wi-Fi to look in. Never a reason to pair again. */
enum class Missing { NoAnswer, NoWifi }

/** The PC closes a terminal with no line typed for this long (PhoneTerminal.IdleTime on the PC). */
const val TERMINAL_IDLE_MS = 5 * 60_000L

/**
 * The connection while the app is in front: connects on start (pairing with a QR link, or signing in with the saved token), reconnects
 * after a drop, looks for the PC on the phone's local network when its saved addresses don't answer, closes on stop. Its background work is only "Show on the PC" ([PhonePanelService]), off by default, with a connection of its own.
 */
class PcSession(private val context: Context) {
    /** The app's texts in its language ([context] is wrapped with it). */
    private val r = context.res()
    private val main = Handler(Looper.getMainLooper())
    private var client: KosClient? = null
    private var started = false
    private var retryMs = 1000L
    private val lans = Lans(context) { main.post { lansChanged() } }
    private val finding = Finding(SystemClock::elapsedRealtime) { Saved.save(context, it) }
    private val reconnect = Runnable { if (started && client == null) saved?.let { connect(it.hosts, it.port, it.fingerprint, null) } }

    var saved by mutableStateOf(Saved.load(context)); private set
    var link by mutableStateOf(Link.Off); private set
    /** The PC didn't answer the last attempt: what to tell the user (null while connected, or before the first attempt ended). */
    var missing by mutableStateOf<Missing?>(null); private set
    var state by mutableStateOf(PcState()); private set
    var deck by mutableStateOf<List<DeckItem>>(emptyList()); private set
    /** The gamemode options' names and explanations, as the PC's Gamemode page shows them (the app's copy until the PC sends them). */
    var optionTexts by mutableStateOf(Options.FALLBACK); private set
    /** The PC's peripherals, read when the Devices tab asks (null: not asked yet). */
    var devices by mutableStateOf<List<Peripheral>?>(null); private set
    /** The terminal: open or not, and what it showed (kept only in memory, for this run of the app). */
    var terminalOpen by mutableStateOf(false); private set
    var terminal by mutableStateOf(""); private set
    /** When the PC's idle timer for the terminal last started (elapsedRealtime): it opened, or a line was taken. The PC closes it
     *  [TERMINAL_IDLE_MS] after that, as the app shows. */
    var terminalActiveAt by mutableStateOf(0L); private set
    var pcName by mutableStateOf(saved?.name ?: "")
    var message by mutableStateOf<String?>(null); private set
    /** The last gamemode press: answered (ok) and confirmed (the state flipped), in milliseconds. */
    var gamemodeAckMs by mutableStateOf<Long?>(null); private set
    var gamemodeSeenMs by mutableStateOf<Long?>(null); private set
    var pendingGamemode by mutableStateOf<Boolean?>(null); private set
    private var pressedAt = 0L

    /** From "hello": the protocol version (2 shows games and sound) and whether power actions and screenshots are on. */
    var pcVersion by mutableStateOf(1); private set
    var power by mutableStateOf(false); private set
    var shotAllowed by mutableStateOf(false); private set
    var clipAllowed by mutableStateOf(false); private set
    /** The PC's phone panel is on in its toolbox; and "Show on the PC" is on here. */
    var panel by mutableStateOf(false); private set
    var panelOn by mutableStateOf(PanelChoice.gate(context).on); private set
    /** The library (null: not asked yet) and the covers answered so far (null: none), decoded once, kept for this run of the app. */
    var games by mutableStateOf<List<Game>?>(null); private set
    val covers = mutableStateMapOf<String, ImageBitmap?>()
    private val coverQueue = CoverQueue()
    var audio by mutableStateOf<Audio?>(null); private set
    /** The last session summary the PC sent while the app was open (shown until dismissed). */
    var summary by mutableStateOf<SessionSummary?>(null); private set
    var shot by mutableStateOf<Pair<Shot, ImageBitmap>?>(null); private set
    var shotPending by mutableStateOf(false); private set
    /** What the last Wake PC did. */
    var woke by mutableStateOf<String?>(null); private set
    /** Typing into the PC's couch field: paced, and sent in order on one thread (a held text never lands after its Enter). */
    private val typePacer = TypePacer()
    private val typeFlush = Runnable { typePacer.due(SystemClock.elapsedRealtime())?.let { sendType(it, false) } }
    private val typeSender = java.util.concurrent.Executors.newSingleThreadExecutor { Thread(it, "kos-type").apply { isDaemon = true } }

    fun start() {
        started = true
        panelOn = PanelChoice.gate(context).on // it may have been turned off in its notification
        finding.again()
        finding.network(lans.now())
        lans.start()
        reconnect.run()
    }

    /** "Search now": the saved addresses and a search at once, whatever the wait was. */
    fun searchNow() {
        finding.again()
        retryMs = 1000
        main.removeCallbacks(reconnect)
        saved?.let { connect(it.hosts, it.port, it.fingerprint, null) }
    }

    /** The phone joined, left or changed a local network: the PC may answer there, so a waiting retry runs now. */
    private fun lansChanged() {
        if (!started || !finding.network(lans.now())) return
        retryMs = 1000
        main.removeCallbacks(reconnect)
        reconnect.run() // nothing when a connection is open or being made
    }

    fun stop() {
        started = false
        lans.stop()
        main.removeCallbacksAndMessages(null)
        client?.close()
        client = null
        terminalOpen = false
        link = Link.Off
    }

    /** Pairs with the link of a QR code (or pasted); the PC is saved once it answers. */
    fun pair(text: String) {
        val l = PairLink.parse(text)
        if (l == null) { message = r.s(R.string.msg_not_a_pairing_code); return }
        message = null
        finding.strangers.clear() // the new code may be for one of them
        connect(l.hosts, l.port, l.fingerprint, l)
    }

    fun showOnPc(on: Boolean) { PanelChoice.set(context.applicationContext ?: context, on); panelOn = on }

    fun forget() {
        stop()
        PanelChoice.forget(context)
        panelOn = false
        Saved.forget(context)
        saved = null
        state = PcState()
        deck = emptyList()
        devices = null
        games = null
        covers.clear()
        audio = null
        shot = null
        summary = null
        woke = null
        missing = null
        started = true
        lans.start() // still in front: pairing again watches the networks too
    }

    fun gamemode(on: Boolean) {
        val c = client ?: return
        pressedAt = SystemClock.elapsedRealtime()
        pendingGamemode = on
        gamemodeAckMs = null
        gamemodeSeenMs = null
        io { c.gamemode(on) }
        main.postDelayed({ if (pendingGamemode == on) pendingGamemode = null }, 15_000) // the button comes back even if the PC never confirms
    }

    fun profile(index: Int) {
        val c = client ?: return
        io { c.profile(index) }
    }

    /** A gamemode or thread director option on the PC's active profile (saved and checked by the PC as KOS Governor does). */
    fun option(key: String, value: Int) {
        val c = client ?: return
        io { c.option(key, value) }
    }

    /** Reads the PC's peripherals (the PC reads them only now). */
    fun refreshDevices() {
        val c = client ?: return
        io { c.devices() }
    }

    /** One peripheral setting; the PC checks it against what the device reported and answers with the device read back. */
    fun device(id: String, key: String, value: Int, color: Int? = null) {
        val c = client ?: return
        io { c.device(id, key, value, color) }
    }

    /** A Stream Deck button: tap opens or closes its program on the PC, hold ends it. */
    fun press(id: String, hold: Boolean) {
        val c = client ?: return
        io { c.deck(id, hold) }
    }

    /** Opens the PC's terminal with the PIN set in its toolbox (the PIN isn't kept on the phone). */
    fun termOpen(pin: String) {
        val c = client ?: return
        io { c.termOpen(pin) }
    }

    fun termIn(text: String) {
        val c = client ?: return
        terminal = TermScreen.append(terminal, "> $text\n")
        io { if (c.termIn(text) < 0) main.post { message = Replies.text(r, "term-bad") } }
    }

    fun dismissMessage() { message = null }

    fun termClose() {
        val c = client ?: return
        io { c.termClose() }
    }

    fun refreshGames() { val c = client ?: return; io { c.games() } }

    /** A game on screen wants its cover: asked one at a time, each once per run of the app. */
    fun wantCover(id: String) { coverQueue.want(id)?.let { askCover(it) } }
    fun cancelCover(id: String) = coverQueue.cancel(id)

    private fun askCover(id: String) {
        val c = client ?: return
        io { if (c.cover(id) < 0) main.post { coverDone(id, null) } }
    }

    private fun coverDone(id: String?, image: ImageBitmap?) {
        val key = id ?: coverQueue.inFlight ?: return
        covers[key] = image
        coverQueue.answered(key)?.let { askCover(it) }
    }

    fun play(id: String) { val c = client ?: return; io { c.play(id) } }

    /** "shutdown", "restart", "sleep" or "lock", after the button was held. */
    fun powerAction(action: String) { val c = client ?: return; io { c.power(action) } }

    fun refreshAudio() { val c = client ?: return; io { c.audio() } }
    fun volume(value: Int, app: String? = null) { val c = client ?: return; io { c.volume(value, app) } }
    fun mute(on: Boolean, app: String? = null) { val c = client ?: return; io { c.mute(on, app) } }
    fun output(id: String) { val c = client ?: return; io { c.output(id) } }
    fun media(key: String) { val c = client ?: return; io { c.media(key) } }

    fun takeShot() {
        val c = client ?: return
        shotPending = true
        io { if (c.shot() < 0) main.post { shotPending = false } }
    }

    /** The couch field's text changed: sent at most once every 100 ms, always the latest. */
    fun typeText(text: String) {
        val now = SystemClock.elapsedRealtime()
        val send = typePacer.change(Typing.clean(text), now)
        if (send != null) sendType(send, false)
        else if (typePacer.pending != null) { main.removeCallbacks(typeFlush); main.postDelayed(typeFlush, typePacer.waitMs(now)) }
    }

    /** Done or Send: the latest text with Enter, at once (it replaces what was held). */
    fun typeEnter(text: String) {
        main.removeCallbacks(typeFlush)
        sendType(typePacer.enter(Typing.clean(text), SystemClock.elapsedRealtime()), true)
    }

    private fun sendType(text: String, enter: Boolean) {
        val c = client ?: return
        typeSender.execute { try { c.type(text, enter) } catch (_: Exception) { } } // a failed send shows as a dropped connection
    }

    /** Asks the PC to save the instant replay's last seconds (the PC shows its own notice when the clip is written). */
    fun saveClip() {
        val c = client ?: return
        io { if (c.clip() >= 0) main.post { message = r.s(R.string.msg_saving_clip) } }
    }

    fun dismissSummary() { summary = null }

    /** Saves the screenshot to Pictures/KOS (MediaStore: no storage permission; Android 10 and newer only, the button shows only there). */
    fun saveShot() {
        val s = shot?.first ?: return
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) return
        io {
            val values = ContentValues().apply {
                put(MediaStore.Images.Media.DISPLAY_NAME, s.file)
                put(MediaStore.Images.Media.MIME_TYPE, "image/jpeg")
                put(MediaStore.Images.Media.RELATIVE_PATH, Environment.DIRECTORY_PICTURES + "/KOS")
            }
            val resolver = context.contentResolver
            val uri = resolver.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, values)
            val ok = uri != null && try { resolver.openOutputStream(uri)?.use { it.write(s.image) } != null } catch (_: Exception) { false }
            if (!ok && uri != null) resolver.delete(uri, null, null)
            main.post { message = r.s(if (ok) R.string.msg_shot_saved else R.string.msg_shot_not_saved) }
        }
    }

    /** Wake-on-LAN with the MAC the PC sent: UDP port 9, the broadcast of the phone's network that holds the PC and 255.255.255.255. */
    fun wake() {
        val pc = saved ?: return
        val packet = WakeOnLan.packet(pc.mac) ?: return
        finding.again() // the router may give it another address as it wakes: searched again soon
        io {
            val nets = try {
                java.net.NetworkInterface.getNetworkInterfaces()?.toList().orEmpty().filter { it.isUp && !it.isLoopback && !it.isPointToPoint }
                    .flatMap { i -> i.interfaceAddresses.filter { it.address is java.net.Inet4Address }.map { LocalNet(it.address.hostAddress ?: "", it.networkPrefixLength.toInt()) } }
            } catch (_: Exception) { emptyList() }
            var sent = 0
            for ((from, to) in WakeOnLan.targets(nets, pc.hosts)) try {
                java.net.DatagramSocket(from?.let { java.net.InetSocketAddress(java.net.InetAddress.getByAddress(ipv4Bytes(it)), 0) }).use { s ->
                    s.broadcast = true
                    s.send(java.net.DatagramPacket(packet, packet.size, java.net.InetAddress.getByAddress(ipv4Bytes(to)), WakeOnLan.PORT))
                    sent++
                }
            } catch (_: Exception) { } // that network refused it: the others may still reach the PC
            main.post { woke = r.s(if (sent > 0) R.string.wake_sent else R.string.wake_not_sent) }
        }
    }

    private fun ipv4Bytes(text: String) = text.split('.').map { it.toInt().toByte() }.toByteArray()

    private fun io(work: () -> Unit) = Thread({ try { work() } catch (_: Exception) { } }, "kos-send").start() // a failed send shows as a dropped connection

    private fun connect(hosts: List<String>, port: Int, fingerprint: String, pairing: PairLink?) {
        client?.close()
        terminalOpen = false // the PC ends the terminal with its connection
        coverQueue.reset() // one cover at a time per connection: what was in flight died with the old one
        shotPending = false
        main.removeCallbacks(typeFlush)
        typePacer.reset()
        link =if (link == Link.Off) Link.Connecting else Link.Retrying
        val began = finding.begin()
        val search = pairing == null && began.first
        val events = Events(hosts, port, fingerprint, pairing)
        val c = KosClient(fingerprint, events, strangers = finding.strangers)
        events.owner = c
        client = c
        Thread({
            try {
                val host = c.reach(hosts, port, { if (search) lans.places() else emptyList() }) { main.post { if (client === c) link = Link.Searching } }
                // the address that answered first, next time (on the main thread before "paired" or "hello" get there)
                main.post { if (client === c) if (pairing != null) events.host = host else saved = saved?.let { finding.answered(it, host) } }
                if (pairing != null) c.pair(pairing.code, deviceName()) else saved?.let { c.auth(it.id, it.token) }
            } catch (e: Exception) {
                main.post {
                    if (client !== c) return@post
                    if (pairing != null) { dropped(r.s(R.string.msg_no_answer, e.message.toString())); return@post }
                    missing = finding.failed(began)
                    dropped(null)
                }
            }
        }, "kos-connect").start()
    }

    private fun dropped(text: String?) {
        client?.close() // whatever it still had open
        client = null
        terminalOpen = false
        coverQueue.reset()
        shotPending = false
        link = Link.Off
        if (text != null) { message = text; return }
        if (saved == null || !started) return
        link = Link.Retrying
        main.postDelayed(reconnect, retryMs)
        retryMs = minOf(retryMs * 2, 10_000)
    }

    private fun deviceName() = (Build.MODEL ?: "Phone").take(40)

    /** A JPEG from the PC as an image, only when its size is within bounds (read first, so a forged header can't ask for a huge bitmap). */
    private fun decode(bytes: ByteArray, maxW: Int, maxH: Int, config: Bitmap.Config): ImageBitmap? {
        val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
        BitmapFactory.decodeByteArray(bytes, 0, bytes.size, bounds)
        if (bounds.outWidth !in 1..maxW || bounds.outHeight !in 1..maxH) return null
        return BitmapFactory.decodeByteArray(bytes, 0, bytes.size, BitmapFactory.Options().apply { inPreferredConfig = config })?.asImageBitmap()
    }

    private inner class Events(val hosts: List<String>, val port: Int, val fingerprint: String, val pairing: PairLink?) : KosClient.Listener {
        var owner: KosClient? = null

        /** On the main thread, and only while this connection is still the session's: one replaced meanwhile changes nothing. */
        private fun mine(work: () -> Unit) { main.post { if (client === owner) work() } }

        /** Where the PC answered (main thread). */
        var host: String? = null

        /** Saved even when the app left the front meanwhile: the PC already counts this phone as paired. */
        override fun onPaired(id: String, token: String) = main.post {
            if (client != null && client !== owner) return@post
            val pc = SavedPc(hosts, port, fingerprint, id, token, "PC").let { p -> host?.let { p.answeredAt(it) } ?: p }
            Saved.save(context, pc)
            saved = pc
        }.let {}

        override fun onHello(pcName: String) = mine {
            link = Link.Online
            retryMs = 1000
            finding.again()
            missing = null
            message = null
            this@PcSession.pcName = pcName
            saved?.let { if (it.name != pcName) { val renamed = it.copy(name = pcName); Saved.save(context, renamed); saved = renamed } }
        }

        override fun onOptionTexts(texts: List<OptionText>) = mine { optionTexts = texts }

        override fun onPcInfo(info: PcInfo) = mine {
            pcVersion = info.version
            power = info.power
            shotAllowed = info.shot
            clipAllowed = info.clip
            panel = info.panel
            PanelChoice.pcSays(context, info.panel)
            woke = null
            // kept with the pairing, for waking the PC when it doesn't answer; a PC that doesn't know it leaves the last one
            saved?.let { if (info.mac.isNotEmpty() && it.mac != info.mac) { val withMac = it.copy(mac = info.mac); Saved.save(context, withMac); saved = withMac } }
        }

        override fun onPanel(on: Boolean) = mine { panel = on; PanelChoice.pcSays(context, on) }

        override fun onGames(games: List<Game>) = mine { this@PcSession.games = games }

        override fun onCover(id: String, image: ByteArray?) {
            val bitmap = image?.let { decode(it, 480, 720, Bitmap.Config.RGB_565) } // off the main thread
            mine { coverDone(id.takeIf { Games.isId(it) }, bitmap) }
        }

        override fun onAudio(audio: Audio) = mine { this@PcSession.audio = audio }

        override fun onSession(summary: SessionSummary) = mine { this@PcSession.summary = summary }

        override fun onShot(shot: Shot?) {
            val bitmap = shot?.let { decode(it.image, 4096, 4096, Bitmap.Config.ARGB_8888) }
            mine {
                shotPending = false
                if (shot != null && bitmap != null) this@PcSession.shot = shot to bitmap else message = Replies.text(r, "shot-failed")
            }
        }

        override fun onState(state: PcState) = mine {
            val before = this@PcSession.state
            this@PcSession.state = state
            if (before.typing != state.typing) { main.removeCallbacks(typeFlush); typePacer.reset() } // a new field starts empty
            if (pendingGamemode == state.gamemode && before.gamemode != state.gamemode) {
                gamemodeSeenMs = SystemClock.elapsedRealtime() - pressedAt
                pendingGamemode = null
            }
        }

        override fun onDeck(deck: List<DeckItem>) = mine { this@PcSession.deck = deck }

        override fun onDevices(devices: List<Peripheral>, partial: Boolean) = mine {
            this@PcSession.devices = if (!partial) devices else this@PcSession.devices?.map { d -> devices.firstOrNull { it.id == d.id } ?: d }
        }

        override fun onTermOut(text: String) = mine { terminal = TermScreen.append(terminal, text) }

        override fun onTermEnd(why: String) = mine {
            terminalOpen = false
            terminal = TermScreen.append(terminal, "\n" + r.s(R.string.term_closed, why) + "\n")
        }

        override fun onReply(n: Int, what: String, ok: Boolean, error: String?, ms: Long) = mine {
            if (what == "type") return@mine // type-closed hid the card (KosClient); type-busy: that one is just dropped
            if (what == "gamemode") if (ok) gamemodeAckMs = ms else pendingGamemode = null
            if (what == "term-open" && ok) { terminalOpen = true; terminalActiveAt = SystemClock.elapsedRealtime(); message = null }
            if (what == "term-in" && ok) terminalActiveAt = SystemClock.elapsedRealtime() // the PC restarted its idle timer for this line
            if (what == "cover") { if (!ok) coverDone(null, null); return@mine } // cover-none: the name shows instead
            if (what == "shot" && !ok) shotPending = false
            if (what == "mute" && ok) refreshAudio() // the PC answers volume and output with "audio" itself, not mute
            if (!ok) message = Replies.text(r, error)
        }

        override fun onEnded(how: Ended, error: String?) = mine {
            if (how == Ended.Closed) return@mine
            if (how == Ended.Refused) {
                missing = null // it did answer
                val text = if (pairingEnded(how, error)) { Saved.forget(context); saved = null; r.s(R.string.msg_access_ended) } else when (error) {
                    "pair-code", "pair-closed", "pair-expired" -> r.s(R.string.msg_code_used)
                    "full" -> r.s(R.string.msg_full)
                    else -> r.s(R.string.msg_refused, error.toString())
                }
                dropped(text)
            } else dropped(if (saved == null) r.s(R.string.msg_lost) else null)
        }
    }
}
