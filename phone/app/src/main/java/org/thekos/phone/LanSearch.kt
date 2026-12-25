package org.thekos.phone

import android.content.Context
import android.net.ConnectivityManager
import android.net.LinkProperties
import android.net.Network
import android.net.NetworkCapabilities
import android.net.NetworkRequest
import java.net.Inet4Address
import java.net.Socket

/** An address to try in a search, and what ties its socket to the network it is on (so it never leaves by another one). */
class Place(val host: String, val bind: (Socket) -> Unit = {})

/** Where the PC may be when its saved addresses don't answer (docs/phone-app.md). Pure (tested on the JVM). */
object LanSearch {
    /** Wi-Fi or a cable, and nothing else: never mobile data, never a VPN. */
    fun isLan(has: (Int) -> Boolean) = (has(NetworkCapabilities.TRANSPORT_WIFI) || has(NetworkCapabilities.TRANSPORT_ETHERNET)) &&
        !has(NetworkCapabilities.TRANSPORT_CELLULAR) && !has(NetworkCapabilities.TRANSPORT_VPN)

    /** "192.168.0.0/24 192.168.0.1"; null for an address that isn't private. */
    fun key(phone: LocalNet, router: String): String? {
        if (!PairLink.isPrivateIpv4(phone.address) || phone.prefix !in 8..30) return null
        val bits = phone.address.split('.').fold(0L) { all, part -> all shl 8 or part.toLong() } and (0xFFFFFFFFL shl (32 - phone.prefix))
        return listOf(24, 16, 8, 0).joinToString(".") { (bits shr it and 255).toString() } + "/" + phone.prefix + " " + router
    }

    /**
     * The other addresses of the phone's network, at most 253: a private one only, and of a network larger than a /24 only the /24 that
     * holds the phone's own address.
     */
    fun hosts(phone: LocalNet): List<String> {
        if (!PairLink.isPrivateIpv4(phone.address) || phone.prefix !in 8..30) return emptyList()
        val start = phone.address.substringBeforeLast('.')
        val own = phone.address.substringAfterLast('.').toInt()
        val size = 1 shl (32 - maxOf(phone.prefix, 24))
        val first = own / size * size
        return (first + 1..first + size - 2).filter { it != own }.map { "$start.$it" }
    }
}

/**
 * When the next search may run: at once after [reset] (the app opened, the phone changed networks, "Search now"), then 10 s after a search
 * that found nothing, 20 s, 40 s, up to two minutes. The saved addresses are still tried in between (one connection each).
 */
class SearchPacer {
    private var next = 0L
    private var waitMs = FIRST

    fun due(now: Long) = now >= next
    fun missed(now: Long) { next = now + waitMs; waitMs = minOf(waitMs * 2, MAX) }
    fun reset() { next = 0; waitMs = FIRST }

    companion object {
        const val FIRST = 10_000L
        const val MAX = 120_000L
    }
}

/** What [PcSession] decides about finding the PC: when to search, what to save, what to tell the user. Pure (tested on the JVM). */
class Finding(private val now: () -> Long, private val save: (SavedPc) -> Unit) {
    val strangers = Strangers()
    private val pacer = SearchPacer()
    private var lans: List<Any> = emptyList()

    /** An attempt starts: whether it may search, and the networks it starts on (for [failed]). */
    fun begin(): Pair<Boolean, List<Any>> = pacer.due(now()) to lans

    /** Search at the next attempt: the app opened, Search now, Wake PC, or the PC was online. */
    fun again() = pacer.reset()

    /** The phone's networks are [current] now: true when they changed (search there at once; an address there is another device). */
    fun network(current: List<Any>): Boolean {
        if (current == lans) return false
        lans = current
        strangers.clear()
        pacer.reset()
        return true
    }

    /** The PC answered at [host]: [pc] with that address first, saved when it wasn't already. */
    fun answered(pc: SavedPc, host: String): SavedPc = pc.answeredAt(host).also { if (it != pc) save(it) }

    /** The attempt that [begin] started found no PC: the next search waits longer, unless the phone changed networks meanwhile. */
    fun failed(began: Pair<Boolean, List<Any>>): Missing {
        if (began.first && began.second == lans) pacer.missed(now())
        return if (lans.isEmpty()) Missing.NoWifi else Missing.NoAnswer
    }
}

/** The phone's local networks now, and a call ([changed], on a system thread) when they may have changed, between [start] and [stop]. */
class Lans(context: Context, private val changed: () -> Unit) {
    private val manager = context.getSystemService(ConnectivityManager::class.java)
    private var watching = false
    private val callback = object : ConnectivityManager.NetworkCallback() {
        override fun onLinkPropertiesChanged(network: Network, properties: LinkProperties) = changed()
        override fun onLost(network: Network) = changed()
    }

    fun start() {
        if (watching) return
        val request = NetworkRequest.Builder().addTransportType(NetworkCapabilities.TRANSPORT_WIFI).addTransportType(NetworkCapabilities.TRANSPORT_ETHERNET).build()
        // it can throw (too many callbacks in the process): the app then still searches, only without noticing a new network at once
        watching = try { manager.registerNetworkCallback(request, callback); true } catch (_: RuntimeException) { false }
    }

    fun stop() {
        if (watching) manager.unregisterNetworkCallback(callback)
        watching = false
    }

    @Suppress("DEPRECATION") // allNetworks: read once per attempt, the callback only says when
    fun now(): List<Pair<Network, LocalNet>> = manager.allNetworks.flatMap { n ->
        val lan = manager.getNetworkCapabilities(n)?.let { c -> LanSearch.isLan(c::hasTransport) } == true
        if (!lan) emptyList()
        else manager.getLinkProperties(n)?.linkAddresses.orEmpty().filter { it.address is Inet4Address }.map { n to LocalNet(it.address.hostAddress ?: "", it.prefixLength) }
    }

    /** Each local network by its range and router: enough to know a network again without asking for the location (its name needs that). */
    @Suppress("DEPRECATION") // as now()
    fun keys(): List<String> = manager.allNetworks.flatMap { n ->
        if (manager.getNetworkCapabilities(n)?.let { c -> LanSearch.isLan(c::hasTransport) } != true) return@flatMap emptyList()
        val p = manager.getLinkProperties(n) ?: return@flatMap emptyList()
        val router = p.routes.firstOrNull { it.isDefaultRoute && it.gateway is Inet4Address }?.gateway?.hostAddress ?: ""
        p.linkAddresses.filter { it.address is Inet4Address }.mapNotNull { a -> LanSearch.key(LocalNet(a.address.hostAddress ?: "", a.prefixLength), router) }
    }.sorted()

    fun places(): List<Place> = now().flatMap { (n, net) -> LanSearch.hosts(net).map { h -> Place(h) { n.bindSocket(it) } } }.distinctBy { it.host }
}
