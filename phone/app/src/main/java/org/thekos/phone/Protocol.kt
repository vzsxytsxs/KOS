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
    val gamemode: Boolean = false, val profile: Int = -1, val profiles: List<String> = emptyList(),
    val game: String = "", val hung: Boolean = false,
) {
    /** This state with the values of a "state" line applied (fields it doesn't hold stay). */
    fun apply(m: JSONObject): PcState = copy(
        cpu = m.optInt("cpu", cpu), cpuTemp = m.optInt("cpuTemp", cpuTemp),
        gpu = m.optInt("gpu", gpu), gpuTemp = m.optInt("gpuTemp", gpuTemp),
        ramUsedMb = m.optInt("ramUsedMb", ramUsedMb), ramTotalMb = m.optInt("ramTotalMb", ramTotalMb),
        fps = m.optInt("fps", fps), gamemode = m.optBoolean("gamemode", gamemode), profile = m.optInt("profile", profile),
        profiles = m.optJSONArray("profiles")?.let { a -> (0 until minOf(a.length(), 32)).map { a.optString(it).take(64) } } ?: profiles,
        game = if (m.has("game")) m.optString("game").take(80) else game,
        hung = m.optBoolean("hung", hung),
    )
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

/** The lines the app sends (the closed list KOS Engine takes). */
object Requests {
    fun pair(n: Int, code: String, name: String) = JSONObject().put("t", "pair").put("n", n).put("code", code).put("name", name.take(40))
    fun auth(n: Int, id: String, token: String) = JSONObject().put("t", "auth").put("n", n).put("id", id).put("token", token)
    fun gamemode(n: Int, on: Boolean) = JSONObject().put("t", "gamemode").put("n", n).put("on", on)
    fun profile(n: Int, index: Int) = JSONObject().put("t", "profile").put("n", n).put("index", index)
    fun ping(n: Int) = JSONObject().put("t", "ping").put("n", n)
}
