package org.thekos.phone

import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.Inet4Address
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.NetworkInterface

/** One IPv4 address of the phone and its network's prefix length (from java.net.NetworkInterface: no permission needed). */
data class LocalNet(val address: String, val prefix: Int)

/**
 * Wake-on-LAN (docs/phone-api.md): the magic packet for the MAC the PC sent in "hello", and where it goes: UDP port 9 of the
 * broadcast address of the phone's network that holds the PC, and 255.255.255.255. Nowhere else.
 */
object WakeOnLan {
    const val PORT = 9
    const val LIMITED = "255.255.255.255"
    private val macRe = Regex("^[0-9A-Fa-f]{2}(:[0-9A-Fa-f]{2}){5}$")

    /** "AA:BB:CC:DD:EE:FF" (either case) as 6 bytes; null for anything else, or the all-zero address. */
    fun parseMac(text: String): ByteArray? {
        if (!macRe.matches(text)) return null
        val bytes = text.split(':').map { it.toInt(16).toByte() }.toByteArray()
        return bytes.takeIf { b -> b.any { it != 0.toByte() } }
    }

    /** 6 × FF, then the MAC 16 times: 102 bytes. */
    fun packet(mac: String): ByteArray? {
        val m = parseMac(mac) ?: return null
        return ByteArray(6) { 0xFF.toByte() } + (1..16).fold(ByteArray(0)) { acc, _ -> acc + m }
    }

    /**
     * Where to send it, as (the phone's address to send from, or null; the destination): for each private network of the phone that holds
     * one of the PC's addresses, its broadcast address and 255.255.255.255 sent from that network's address (so neither leaves on mobile
     * data); with no such network, only 255.255.255.255.
     */
    fun targets(nets: List<LocalNet>, pcHosts: List<String>): List<Pair<String?, String>> {
        val pcs = pcHosts.filter { PairLink.isPrivateIpv4(it) }.map { ipv4(it) }
        val out = nets.filter { PairLink.isPrivateIpv4(it.address) && it.prefix in 8..30 }.flatMap { n ->
            val mask = (-1L shl (32 - n.prefix)) and 0xFFFFFFFFL
            val net = ipv4(n.address) and mask
            if (pcs.none { it and mask == net }) emptyList()
            else listOf(n.address to dotted(net or (mask xor 0xFFFFFFFFL)), n.address to LIMITED)
        }.distinct()
        return out.ifEmpty { listOf(null to LIMITED) }
    }

    /** Sends it on the phone's networks; false when none took it. Blocking. */
    fun send(pc: SavedPc): Boolean {
        val packet = packet(pc.mac) ?: return false
        val nets = try {
            NetworkInterface.getNetworkInterfaces()?.toList().orEmpty().filter { it.isUp && !it.isLoopback && !it.isPointToPoint }
                .flatMap { i -> i.interfaceAddresses.filter { it.address is Inet4Address }.map { LocalNet(it.address.hostAddress ?: "", it.networkPrefixLength.toInt()) } }
        } catch (_: Exception) { emptyList() }
        var sent = false
        for ((from, to) in targets(nets, pc.hosts)) try {
            DatagramSocket(from?.let { InetSocketAddress(InetAddress.getByAddress(bytes(it)), 0) }).use { s ->
                s.broadcast = true
                s.send(DatagramPacket(packet, packet.size, InetAddress.getByAddress(bytes(to)), PORT))
                sent = true
            }
        } catch (_: Exception) { } // that network refused it: the others may still reach the PC
        return sent
    }

    private fun bytes(text: String) = text.split('.').map { it.toInt().toByte() }.toByteArray()
    private fun ipv4(text: String) = text.split('.').fold(0L) { acc, p -> (acc shl 8) or p.toLong() }
    private fun dotted(v: Long) = (3 downTo 0).joinToString(".") { ((v shr (8 * it)) and 0xFF).toString() }
}
