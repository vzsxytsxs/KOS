package org.thekos.phone

import org.json.JSONObject

/**
 * The link in the toolbox's QR code: kos://pair?h=<PC addresses>&p=<port>&f=<certificate SHA-256>&c=<one-time code>.
 * Only private IPv4 addresses are taken (192.168/16, 10/8, 172.16/12, 169.254/16): the app never connects outside the local network,
 * even with a planted QR code.
 */
data class PairLink(val hosts: List<String>, val port: Int, val fingerprint: String, val code: String) {
    companion object {
        private val fingerprintRe = Regex("^[0-9A-F]{64}$")
        private val codeRe = Regex("^[A-Za-z0-9_-]{16,64}$")

        fun parse(text: String): PairLink? {
            val t = text.trim()
            if (!t.startsWith("kos://pair?") || t.length > 512) return null
            val query = t.removePrefix("kos://pair?").split('&').mapNotNull {
                val i = it.indexOf('=')
                if (i <= 0) null else it.substring(0, i) to it.substring(i + 1)
            }.toMap()
            val hosts = query["h"]?.split(',')?.filter { isPrivateIpv4(it) }?.take(3) ?: return null
            val port = query["p"]?.toIntOrNull()?.takeIf { it in 1..65535 } ?: return null
            val fingerprint = query["f"]?.uppercase()?.takeIf { fingerprintRe.matches(it) } ?: return null
            val code = query["c"]?.takeIf { codeRe.matches(it) } ?: return null
            if (hosts.isEmpty()) return null
            return PairLink(hosts, port, fingerprint, code)
        }

        /** A dotted IPv4 literal (no names: nothing is looked up) in a private or link-local range. */
        fun isPrivateIpv4(text: String): Boolean {
            val parts = text.split('.')
            if (parts.size != 4 || parts.any { it.isEmpty() || it.length > 3 || !it.all(Char::isDigit) }) return false
            val b = parts.map { it.toInt() }
            if (b.any { it > 255 }) return false
            return b[0] == 10 || (b[0] == 172 && b[1] in 16..31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254)
        }
    }
}

/** What KOS Engine sends: -1 (numbers) or "" (text) means unknown. A "state" line holds only what changed. */
data class PcState(
    val cpu: Int = -1, val cpuTemp: Int = -1, val gpu: Int = -1, val gpuTemp: Int = -1,
    val ramUsedMb: Int = -1, val ramTotalMb: Int = -1, val fps: Int = -1,
    /** The game's last frame time (RTSS), µs; the GPU's memory and clock. */
    val frameTimeUs: Int = -1, val vramUsedMb: Int = -1, val vramTotalMb: Int = -1, val gpuClockMhz: Int = -1,
    val gamemode: Boolean = false, val profile: Int = -1, val profiles: List<String> = emptyList(),
    val game: String = "", val hung: Boolean = false,
    /** The profile of the game that turned gamemode on with settings of its own ("" = the active profile). */
    val gameProfile: String = "",
    /** The ids of the Stream Deck buttons whose program runs on the PC. */
    val running: List<String> = emptyList(),
    val director: Director = Director(),
    /** The gamemode and thread director options of the PC's active profile (name to 0/1 or a number). */
    val options: Map<String, Int> = emptyMap(),
    /** Options on in the profile that the PC holds off now (anti-cheat compatibility). */
    val held: List<String> = emptyList(),
    /** The library id of the game that turned gamemode on ("" none; protocol version 2). */
    val gameId: String = "",
    /** KOS Engine's instant replay is recording: "Save clip" keeps its last seconds. */
    val replay: Boolean = false,
    /** KOS couch mode on the PC has a text field open and waits for text (protocol version 3), and what that field is ("" unsaid). */
    val typing: Boolean = false, val typingLabel: String = "",
) {
    /** This state with the values of a "state" line applied (fields it doesn't hold stay). */
    fun apply(m: JSONObject): PcState = copy(
        cpu = m.optInt("cpu", cpu), cpuTemp = m.optInt("cpuTemp", cpuTemp),
        gpu = m.optInt("gpu", gpu), gpuTemp = m.optInt("gpuTemp", gpuTemp),
        ramUsedMb = m.optInt("ramUsedMb", ramUsedMb), ramTotalMb = m.optInt("ramTotalMb", ramTotalMb),
        fps = m.optInt("fps", fps), frameTimeUs = m.optInt("frameTimeUs", frameTimeUs), vramUsedMb = m.optInt("vramUsedMb", vramUsedMb),
        vramTotalMb = m.optInt("vramTotalMb", vramTotalMb), gpuClockMhz = m.optInt("gpuClockMhz", gpuClockMhz), gamemode = m.optBoolean("gamemode", gamemode), profile = m.optInt("profile", profile),
        profiles = m.optJSONArray("profiles")?.let { a -> (0 until minOf(a.length(), 32)).map { a.optString(it).take(64) } } ?: profiles,
        game = if (m.has("game")) m.optString("game").take(80) else game,
        gameProfile = if (m.has("gameProfile")) m.optString("gameProfile").take(64) else gameProfile,
        hung = m.optBoolean("hung", hung),
        running = m.optJSONArray("running")?.let { a -> (0 until minOf(a.length(), Deck.MAX)).map { a.optString(it) }.filter { Deck.isId(it) } } ?: running,
        director = m.optJSONObject("director")?.let { Director.parse(it) } ?: director,
        options = m.optJSONObject("options")?.let { o -> o.keys().asSequence().filter { it in Options.KEYS }.associateWith { o.optInt(it) } } ?: options,
        held = m.optJSONArray("held")?.let { a -> (0 until minOf(a.length(), 32)).map { a.optString(it) } } ?: held,
        // never cut: it is compared with the library's ids as they are
        gameId = if (m.has("gameId")) m.optString("gameId").takeIf { Games.isId(it) } ?: "" else gameId,
        replay = flag(m, "replay", replay),
        typing = flag(m, "typing", typing),
        typingLabel = if (m.has("typingLabel")) m.optString("typingLabel").take(60) else typingLabel,
    )
}

/** A flag the PC may send as true/false or 1/0. */
internal fun flag(m: JSONObject, name: String, default: Boolean = false): Boolean = when (val v = m.opt(name)) {
    is Boolean -> v
    is Number -> v.toInt() != 0
    else -> default
}

/** What "hello" says besides the PC's name: the protocol version, the MAC for Wake-on-LAN ("" unknown) and whether power actions, screenshots and saving clips are on. */
data class PcInfo(val version: Int = 1, val mac: String = "", val power: Boolean = false, val shot: Boolean = false, val clip: Boolean = false,
    /** Its toolbox's phone panel is on (protocol version 4). */
    val panel: Boolean = false) {
    companion object {
        fun parse(m: JSONObject) = PcInfo(
            version = m.optInt("v", 1), mac = m.optString("mac").takeIf { WakeOnLan.parseMac(it) != null }?.uppercase() ?: "", power = flag(m, "power"),
            shot = flag(m, "shot"), clip = flag(m, "clip"), panel = flag(m, "panel"),
        )
    }
}

/** A game of the PC's library: [lastPlayed] in Unix seconds (0 unknown), [profile] its own Governor profile ("" the active one). */
data class Game(val id: String, val name: String, val launcher: String, val lastPlayed: Long, val profile: String)

object Games {
    const val MAX = 300
    const val MAX_COVER = 48 * 1024

    /** A library id as the PC sent it, sent back unchanged: no control characters, and a "play" or "cover" line with it fits the PC's 1024 bytes. */
    fun isId(id: String) = id.isNotEmpty() && id.length <= 1024 && id.none { it.isISOControl() } && Requests.cover(Int.MAX_VALUE, id) != null && Requests.play(Int.MAX_VALUE, id) != null

    /** The games of a "games" line, in the PC's order (newest played first); one whose id couldn't be sent back is left out. */
    fun parse(m: JSONObject): List<Game> {
        val a = m.optJSONArray("games") ?: return emptyList()
        return (0 until minOf(a.length(), MAX)).mapNotNull { a.optJSONObject(it) }.filter { isId(it.optString("id")) }.map {
            Game(it.optString("id"), it.optString("name").take(120), it.optString("launcher").take(24), maxOf(0L, it.optLong("lastPlayed")), it.optString("profile").take(64))
        }.distinctBy { it.id } // the grid keys its tiles by id: a repeated one would throw
    }

    /** A "cover" line: the game's id and its JPEG; null when the id or the image isn't one. */
    fun cover(m: JSONObject): Pair<String, ByteArray>? {
        val id = m.optString("id").takeIf { isId(it) } ?: return null
        return id to (jpeg(m.optString("image"), MAX_COVER) ?: return null)
    }
}

/** Decoded base64 that is a JPEG (FF D8 FF) of at most [max] bytes, else null. */
internal fun jpeg(text: String, max: Int): ByteArray? {
    if (text.isEmpty() || text.length > (max + 2) / 3 * 4) return null
    val bytes = try { java.util.Base64.getDecoder().decode(text) } catch (_: IllegalArgumentException) { return null }
    return if (bytes.size in 3..max && bytes[0] == 0xFF.toByte() && bytes[1] == 0xD8.toByte() && bytes[2] == 0xFF.toByte()) bytes else null
}

data class AudioOutput(val id: String, val name: String, val default: Boolean)
data class AudioApp(val id: String, val name: String, val volume: Int, val muted: Boolean)

/** The PC's sound: the default output's volume (0–100) and mute, the outputs, and the programs playing sound now. */
data class Audio(val volume: Int, val muted: Boolean, val outputs: List<AudioOutput>, val apps: List<AudioApp>) {
    companion object {
        private val idRe = Regex("^[0-9A-Fa-f]{12}$")

        fun parse(m: JSONObject) = Audio(
            m.optInt("volume").coerceIn(0, 100), flag(m, "muted"),
            m.optJSONArray("outputs")?.let { a ->
                (0 until minOf(a.length(), 32)).mapNotNull { a.optJSONObject(it) }.filter { idRe.matches(it.optString("id")) }
                    .map { AudioOutput(it.optString("id"), it.optString("name").take(80), flag(it, "default")) }
            } ?: emptyList(),
            m.optJSONArray("apps")?.let { a ->
                (0 until minOf(a.length(), 24)).mapNotNull { a.optJSONObject(it) }.filter { idRe.matches(it.optString("id")) }
                    .map { AudioApp(it.optString("id"), it.optString("name").take(60), it.optInt("volume").coerceIn(0, 100), flag(it, "muted")) }
            } ?: emptyList(),
        )
    }
}

/** The summary the PC sends when gamemode turns off: -1 = unknown. */
data class SessionSummary(val game: String, val minutes: Int, val fps: Int, val low1: Int, val cpuTemp: Int, val gpuTemp: Int, val summary: String) {
    /** The lines to show (label to value); an unknown value is left out. */
    fun lines(r: Res): List<Pair<String, String>> = buildList {
        add(r.s(R.string.session_played) to "$minutes min")
        if (fps >= 0) add(r.s(R.string.session_fps) to fps.toString())
        if (low1 >= 0) add(r.s(R.string.session_low1) to low1.toString())
        if (cpuTemp >= 0) add(r.s(R.string.session_cpu) to "$cpuTemp °C")
        if (gpuTemp >= 0) add(r.s(R.string.session_gpu) to "$gpuTemp °C")
    }

    companion object {
        private fun known(v: Int) = if (v < 0) -1 else v
        fun parse(m: JSONObject) = SessionSummary(
            m.optString("game").take(80), maxOf(0, m.optInt("minutes")), known(m.optInt("fps", -1)), known(m.optInt("low1", -1)),
            known(m.optInt("cpuTemp", -1)), known(m.optInt("gpuTemp", -1)), m.optString("summary").take(300),
        )
    }
}

/** A screenshot from the PC: the JPEG, its size and the name of the file saved on the PC (cleaned, for saving it on the phone). */
class Shot(val image: ByteArray, val w: Int, val h: Int, val file: String) {
    companion object {
        const val MAX = 700 * 1024
        private val unsafe = Regex("[^A-Za-z0-9 ._-]")

        fun parse(m: JSONObject): Shot? {
            val image = jpeg(m.optString("image"), MAX) ?: return null
            val name = unsafe.replace(m.optString("file").substringAfterLast('\\').substringAfterLast('/'), "").trim().take(80)
            return Shot(image, m.optInt("w"), m.optInt("h"), if (name.endsWith(".jpg", true) && name.length > 4) name else "KOS screenshot.jpg")
        }
    }
}

/** Covers asked one at a time per connection: the games on screen want theirs, the next goes once the last one is answered. */
class CoverQueue {
    private val wanted = LinkedHashSet<String>()
    private val done = HashSet<String>()
    var inFlight: String? = null; private set

    /** A game on screen wants its cover; returns the id to ask for now, if any. */
    fun want(id: String): String? { if (id !in done && id != inFlight) wanted.add(id); return next() }
    /** It left the screen before its turn. */
    fun cancel(id: String) { wanted.remove(id) }
    /** The answer to the cover in flight (its id, or null for a refusal such as cover-none); returns the next id to ask for. */
    fun answered(id: String?): String? { (id ?: inFlight)?.let { done.add(it) }; inFlight = null; return next() }
    /** The connection dropped: nothing is in flight any more; covers already answered stay. */
    fun reset() { inFlight = null; wanted.clear() }

    private fun next(): String? {
        if (inFlight != null) return null
        val id = wanted.firstOrNull() ?: return null
        wanted.remove(id)
        inFlight = id
        return id
    }
}

/** What the PC's thread director does now: the game, its cores and load, its busiest threads (a core of their own, or -1) and what it moved. */
data class Director(
    val active: Boolean = false, val game: String = "", val cores: String = "", val widened: Boolean = false, val load: Int = 0,
    val threads: List<DirectorThread> = emptyList(), val moved: List<String> = emptyList(), val lowered: List<String> = emptyList(),
    val history: List<String> = emptyList(),
    /** It widens to every core at [widenAt] % for [widenSeconds] s ([hotSeconds] counted so far). */
    val widenAt: Int = 0, val widenSeconds: Int = 0, val hotSeconds: Int = 0,
    /** Each logical processor as the PC's Director page shows it. */
    val grid: List<DirectorCore> = emptyList(),
) {
    companion object {
        private fun strings(m: JSONObject, name: String, max: Int) =
            m.optJSONArray(name)?.let { a -> (0 until minOf(a.length(), max)).map { a.optString(it).take(80) } } ?: emptyList()

        fun parse(m: JSONObject) = Director(
            active = m.optBoolean("active"), game = m.optString("game").take(80), cores = m.optString("cores").take(40),
            widened = m.optBoolean("widened"), load = m.optInt("load"),
            threads = m.optJSONArray("threads")?.let { a ->
                (0 until minOf(a.length(), 16)).mapNotNull { a.optJSONObject(it) }.map {
                    DirectorThread(it.optInt("tid"), it.optString("name").take(40), it.optInt("busy"), it.optInt("cpu", -1), it.optString("decision").take(80))
                }
            } ?: emptyList(),
            moved = strings(m, "moved", 16), lowered = strings(m, "lowered", 16), history = strings(m, "history", 8),
            widenAt = m.optInt("widenAt").coerceIn(0, 100), widenSeconds = m.optInt("widenSeconds").coerceIn(0, 3600), hotSeconds = m.optInt("hotSeconds").coerceIn(0, 3600),
            grid = m.optJSONArray("grid")?.let { a ->
                (0 until minOf(a.length(), 128)).mapNotNull { a.optJSONObject(it) }.map {
                    DirectorCore(it.optInt("cpu"), it.optString("role").take(16), it.optInt("busy").coerceIn(0, 100), it.optString("thread").take(40))
                }
            } ?: emptyList(),
        )
    }
}

data class DirectorThread(val tid: Int, val name: String, val busy: Int, val cpu: Int, val decision: String)

/** A logical processor: "Game", "Own" (a thread's core of its own: [thread], [busy] %), "Free", "Avoided" or "Other". */
data class DirectorCore(val cpu: Int, val role: String, val busy: Int, val thread: String)

/** One gamemode option as the PC's Gamemode page shows it: its group, name and explanation (the "i" sheet). */
data class OptionText(val key: String, val group: String, val name: String, val help: String)

/**
 * The options the phone may change on the PC (the PC takes exactly these keys). Their texts come from the PC ("hello", the same ones KOS
 * Governor shows); [FALLBACK] is only for a PC too old to send them, and a test on the PC side keeps it equal to the PC's (Txt.GamemodeOptions).
 */
object Options {
    val FALLBACK = listOf(
        OptionText("autoGamemode", "Turning on", "Turn on when a game starts", "Gamemode turns on by itself when a listed game opens, and off after the last one closes. Turned on by hand stays on until you turn it off; turned off by hand while a game runs stays off until that game closes."),
        OptionText("threadDirector", "CPU", "Thread director", "The game's busiest threads get a core of their own that the rest of the game stays off; worker and pool threads, threads the game pinned and threads with a rule are left alone. Undone when the game closes."),
        OptionText("heavyThreads", "CPU", "Threads with their own core", "How many of the game's busiest threads (1 to 4) get a core of their own. Automatic: one when the game has up to 6 physical cores, two when it has more."),
        OptionText("moveBackground", "CPU", "Move other programs off the game's cores", "While the thread director runs, other programs leave the cores the game uses."),
        OptionText("normalizePriorities", "CPU", "Lower other programs' Realtime and time-critical threads", "While the thread director runs, other programs' Realtime priority drops to High and their time-critical threads to Highest, so none can push the game's threads aside."),
        OptionText("avoidInterrupts", "CPU", "Avoid the cores with the most interrupt work", "The game's busiest threads stay off the cores busiest with driver work (DPC/ISR). A short trace once a minute outside gamemode finds them."),
        OptionText("cStatesOff", "CPU", "Disable processor idle states", "On the active power plan. Lower latency; higher power use and temperature, even when idle."),
        OptionText("stopWindowsUpdate", "Windows", "No updates while you play", "While a game is open or gamemode is on, Windows Update, Microsoft Store updates and Delivery Optimization are stopped, also when Windows starts them again. What was running starts again after the last game closes. The same for every profile."),
        OptionText("stopSearch", "Windows", "Stop Windows Search indexing", "Stops the indexer (WSearch); searching files still works, without the index."),
        OptionText("transparencyOff", "Windows", "Turn off transparency effects", "Windows' transparency effects are off while gamemode is on. Same as Personalization › Colors › Transparency effects."),
        OptionText("keepAwake", "Windows", "Keep the PC and the screen awake", "For controller play and long loading screens, where nothing resets the idle timer: the PC and the screen don't sleep while gamemode is on."),
        OptionText("dwmMmcss", "Windows", "Desktop compositor in MMCSS", "DWM (the desktop compositor) runs in the multimedia scheduling class while gamemode is on, for steadier frame pacing in windowed and borderless games."),
        OptionText("cleanMemory", "Memory", "Clean memory when gamemode turns on", "Once, after the wait you choose: trims the memory of open programs and purges the standby list. Left alone: Windows processes like Explorer, the games, what they opened, their launcher and anti-cheats."),
        OptionText("wifiLowLatency", "Network and audio", "Wi-Fi without background scans", "Connected Wi-Fi adapters stop scanning for other networks (ping spikes) and use the driver's streaming mode. No effect on wired connections."),
        OptionText("lowLatencyAudio", "Network and audio", "Low-latency audio", "The default playback device runs at the driver's smallest buffer instead of 10 ms. Only if the driver supports it; can crackle under heavy CPU load."),
        OptionText("backgroundEfficiency", "Background programs", "Efficiency mode for background programs", "Programs behind the game run in efficiency mode (EcoQoS), back to automatic when gamemode turns off. Left alone: games, the program in front, Windows' own, voice and capture programs (Discord, OBS, Voicemeeter) and programs with a rule: add a rule to keep one out."),
        OptionText("restrainBackground", "Background programs", "Lower busy background programs", "A background program that keeps using more than 15 % of the CPU for 6 s drops to Below normal priority until it has been quiet for 15 s. The same programs are left alone as for efficiency mode."),
    )
    val KEYS = FALLBACK.map { it.key }.toSet()

    /** The PC's texts from a "hello" line: only keys the app knows, bounded; a key the PC didn't send keeps its fallback. Null: none sent. */
    fun parse(m: JSONObject): List<OptionText>? {
        val a = m.optJSONArray("optionTexts") ?: return null
        val sent = (0 until minOf(a.length(), 64)).mapNotNull { a.optJSONObject(it) }.filter { it.optString("key") in KEYS }
            .associate { it.optString("key") to OptionText(it.optString("key"), it.optString("group").take(40), it.optString("name").take(80), it.optString("help").take(400)) }
        return FALLBACK.map { f -> sent[f.key]?.takeIf { it.name.isNotBlank() } ?: f }
    }
}

/** A mouse, keyboard or dock the PC supports: its values now and the settings ("dpi", "polling", "profile", "lighting", "brightness") the phone may change. */
data class Peripheral(
    val id: String, val name: String, val kind: String, val dpi: Int?, val dpiMin: Int?, val dpiMax: Int?, val dpiStep: Int?,
    val pollingHz: Int?, val pollingRates: List<Int>, val profile: Int?, val profiles: Int?, val effect: String?, val color: Int?,
    val brightness: Int?, val settings: List<String>, val dockBattery: Boolean, val asleep: Boolean,
    /** Its battery in % (null: none reported) and whether it charges. */
    val battery: Int? = null, val charging: Boolean = false,
) {
    companion object {
        private val idRe = Regex("^[0-9A-F]{12}$")
        private fun int(m: JSONObject, name: String) = if (m.has(name) && !m.isNull(name)) m.optInt(name) else null

        /** The devices of a "devices" or "device" line; ones with a bad id are left out. */
        fun parse(m: JSONObject): List<Peripheral> {
            val a = m.optJSONArray("devices") ?: return emptyList()
            return (0 until minOf(a.length(), 32)).mapNotNull { a.optJSONObject(it) }.filter { idRe.matches(it.optString("id")) }.map { d ->
                Peripheral(
                    d.optString("id"), d.optString("name").take(48), d.optString("kind").take(16), int(d, "dpi"), int(d, "dpiMin"), int(d, "dpiMax"), int(d, "dpiStep"),
                    int(d, "pollingHz"), d.optJSONArray("pollingRates")?.let { r -> (0 until minOf(r.length(), 16)).map { r.optInt(it) } } ?: emptyList(),
                    int(d, "profile"), int(d, "profiles"), d.optString("effect", "").ifEmpty { null }, int(d, "color"), int(d, "brightness"),
                    d.optJSONArray("settings")?.let { s -> (0 until minOf(s.length(), 8)).map { s.optString(it) } } ?: emptyList(),
                    d.optBoolean("dockBattery"), d.optBoolean("asleep"),
                    int(d, "battery")?.coerceIn(0, 100), d.optBoolean("charging"),
                )
            }
        }
    }
}

/** A Stream Deck button as the PC sends it: an id to press, a name and a small PNG icon (never the program behind it). */
class DeckItem(val id: String, val name: String, val icon: ByteArray?)

object Deck {
    const val MAX = 24
    const val MAX_ICON = 16 * 1024
    private val idRe = Regex("^[A-Za-z0-9_-]{1,32}$")

    fun isId(id: String) = idRe.matches(id)

    /** The buttons of a "deck" line; ones with a bad id are left out, a bad icon is dropped (the name shows instead). */
    fun parse(m: JSONObject): List<DeckItem> {
        val a = m.optJSONArray("deck") ?: return emptyList()
        return (0 until minOf(a.length(), MAX)).mapNotNull { i ->
            val b = a.optJSONObject(i) ?: return@mapNotNull null
            val id = b.optString("id").takeIf { isId(it) } ?: return@mapNotNull null
            DeckItem(id, b.optString("name").take(32), icon(b.optString("icon", "")))
        }
    }

    private fun icon(text: String): ByteArray? {
        if (text.isEmpty() || text.length > (MAX_ICON + 2) / 3 * 4) return null
        val bytes = try { java.util.Base64.getDecoder().decode(text) } catch (_: IllegalArgumentException) { return null }
        val png = byteArrayOf(0x89.toByte(), 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)
        return if (bytes.size in 8..MAX_ICON && bytes.copyOfRange(0, 8).contentEquals(png)) bytes else null
    }
}

/** In-app warnings while the app is open (no notifications): a hot CPU or GPU, a game that stopped responding. */
enum class Alert { GpuHot, CpuHot, GameHung }

object Alerts {
    const val GPU_HOT_C = 85
    const val CPU_HOT_C = 90

    fun of(s: PcState): List<Alert> = buildList {
        if (s.gpuTemp >= GPU_HOT_C) add(Alert.GpuHot)
        if (s.cpuTemp >= CPU_HOT_C) add(Alert.CpuHot)
        if (s.hung) add(Alert.GameHung)
    }
}

/** What the app says when the PC refuses a request (the "error" of docs/phone-api.md). */
object Replies {
    fun text(r: Res, error: String?): String = when (error) {
        "profile" -> r.s(R.string.reply_profile)
        "deck-unknown" -> r.s(R.string.reply_deck_unknown)
        "deck-missing" -> r.s(R.string.reply_deck_missing)
        "deck-needs-admin" -> r.s(R.string.reply_deck_needs_admin)
        "deck-no-window" -> r.s(R.string.reply_deck_no_window)
        "deck-not-running" -> r.s(R.string.reply_deck_not_running)
        "deck-invalid", "deck-failed" -> r.s(R.string.reply_deck_failed)
        "option" -> r.s(R.string.reply_option)
        "device-unknown" -> r.s(R.string.reply_device_unknown)
        "device-refused" -> r.s(R.string.reply_device_refused)
        "device-dock-battery" -> r.s(R.string.reply_device_dock_battery)
        "device-failed" -> r.s(R.string.reply_device_failed)
        "term-off" -> r.s(R.string.reply_term_off)
        "term-not-allowed" -> r.s(R.string.reply_term_not_allowed)
        "term-no-pin" -> r.s(R.string.reply_term_no_pin)
        "term-pin" -> r.s(R.string.reply_term_pin)
        "term-locked" -> r.s(R.string.reply_term_locked)
        "term-busy" -> r.s(R.string.reply_term_busy)
        "term-closed" -> r.s(R.string.reply_term_closed)
        "term-bad" -> r.s(R.string.reply_term_bad)
        "term-history" -> r.s(R.string.reply_term_history)
        "term-failed" -> r.s(R.string.reply_term_failed)
        "term-uac-off" -> r.s(R.string.reply_term_uac_off)
        "term-admin-account" -> r.s(R.string.reply_term_admin_account)
        "game-unknown" -> r.s(R.string.reply_game_unknown)
        "game-failed" -> r.s(R.string.reply_game_failed)
        "power-off" -> r.s(R.string.reply_power_off)
        "power-failed" -> r.s(R.string.reply_power_failed)
        "audio-unknown" -> r.s(R.string.reply_audio_unknown)
        "audio-failed" -> r.s(R.string.reply_audio_failed)
        "shot-off" -> r.s(R.string.reply_shot_off)
        "shot-busy" -> r.s(R.string.reply_shot_busy)
        "shot-failed" -> r.s(R.string.reply_shot_failed)
        "clip-off" -> r.s(R.string.reply_clip_off)
        "clip-busy" -> r.s(R.string.reply_clip_busy)
        "clip-limit" -> r.s(R.string.reply_clip_limit)
        "replay-off" -> r.s(R.string.reply_replay_off)
        "replay-not-recording" -> r.s(R.string.reply_replay_not_recording)
        "replay-unavailable" -> r.s(R.string.reply_replay_unavailable)
        else -> r.s(R.string.reply_other, error.toString()) // the PC's code as it came
    }
}

/** The lines the app sends (the closed list KOS Engine takes). */
object Requests {
    fun pair(n: Int, code: String, name: String) = JSONObject().put("t", "pair").put("n", n).put("code", code).put("name", name.take(40))
    fun auth(n: Int, id: String, token: String, link: Boolean = false) = JSONObject().put("t", "auth").put("n", n).put("id", id).put("token", token).also { if (link) it.put("link", true) }
    fun gamemode(n: Int, on: Boolean) = JSONObject().put("t", "gamemode").put("n", n).put("on", on)
    fun profile(n: Int, index: Int) = JSONObject().put("t", "profile").put("n", n).put("index", index)
    fun ping(n: Int) = JSONObject().put("t", "ping").put("n", n)
    /** Only the button's id: the PC runs what its toolbox saved for it. */
    fun option(n: Int, key: String, value: Int) = JSONObject().put("t", "option").put("n", n).put("key", key).put("value", value)
    fun devices(n: Int) = JSONObject().put("t", "devices").put("n", n)
    fun device(n: Int, id: String, key: String, value: Int, color: Int? = null) = JSONObject().put("t", "device").put("n", n).put("id", id).put("key", key).put("value", value).also { if (color != null) it.put("color", color) }
    fun deck(n: Int, id: String, hold: Boolean) = JSONObject().put("t", "deck").put("n", n).put("id", id).put("hold", hold)
    fun termOpen(n: Int, pin: String) = JSONObject().put("t", "term-open").put("n", n).put("pin", pin)
    /** A line for the terminal; null when the PC wouldn't take it (its line limit, 1024 bytes, or the command's, 900 characters). */
    fun termIn(n: Int, text: String): JSONObject? =
        JSONObject().put("t", "term-in").put("n", n).put("text", text).takeIf { text.length <= 900 && it.toString().toByteArray(Charsets.UTF_8).size < 1024 }
    fun termClose(n: Int) = JSONObject().put("t", "term-close").put("n", n)

    // protocol version 2
    fun games(n: Int) = JSONObject().put("t", "games").put("n", n)
    /** Only the library id; null when the line wouldn't fit the PC's 1024 bytes. */
    fun cover(n: Int, id: String) = JSONObject().put("t", "cover").put("n", n).put("id", id).takeIf { fits(it) }
    fun play(n: Int, id: String) = JSONObject().put("t", "play").put("n", n).put("id", id).takeIf { fits(it) }
    val POWER = listOf("shutdown", "restart", "sleep", "lock")
    fun power(n: Int, action: String) = JSONObject().put("t", "power").put("n", n).put("action", action.also { require(it in POWER) })
    fun audio(n: Int) = JSONObject().put("t", "audio").put("n", n)
    /** The default output's volume, or one program's ([app] its id). */
    fun volume(n: Int, value: Int, app: String? = null) = JSONObject().put("t", "volume").put("n", n).put("value", value.coerceIn(0, 100)).also { if (app != null) it.put("app", app) }
    fun mute(n: Int, on: Boolean, app: String? = null) = JSONObject().put("t", "mute").put("n", n).put("value", if (on) 1 else 0).also { if (app != null) it.put("app", app) }
    fun output(n: Int, id: String) = JSONObject().put("t", "output").put("n", n).put("id", id)
    val MEDIA = listOf("previous", "playpause", "next")
    fun media(n: Int, key: String) = JSONObject().put("t", "media").put("n", n).put("key", key.also { require(it in MEDIA) })
    fun shot(n: Int) = JSONObject().put("t", "shot").put("n", n)
    fun clip(n: Int) = JSONObject().put("t", "clip").put("n", n)

    // protocol version 3
    /** The couch field's whole text, cleaned to what the PC takes ([Typing.clean]); [enter] confirms it. */
    fun type(n: Int, text: String, enter: Boolean) = JSONObject().put("t", "type").put("n", n).put("text", Typing.clean(text)).put("enter", enter)

    private fun fits(m: JSONObject) = m.toString().toByteArray(Charsets.UTF_8).size < 1024
}

/** What the terminal shows: the PC's output as it comes, the oldest dropped past [max] characters. */
object TermScreen {
    const val MAX = 64 * 1024
    fun append(screen: String, text: String, max: Int = MAX): String {
        val all = screen + text
        return if (all.length <= max) all else all.substring(all.length - max)
    }
}
