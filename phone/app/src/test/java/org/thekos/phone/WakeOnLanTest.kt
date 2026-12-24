package org.thekos.phone

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class WakeOnLanTest {
    @Test fun the_magic_packet_is_six_FF_then_the_mac_sixteen_times() {
        val p = WakeOnLan.packet("0a:1B:2c:3D:4e:5F")!!
        val mac = byteArrayOf(0x0A, 0x1B, 0x2C, 0x3D, 0x4E, 0x5F)
        val expected = ByteArray(102)
        for (i in 0 until 6) expected[i] = 0xFF.toByte()
        for (r in 0 until 16) for (i in 0 until 6) expected[6 + r * 6 + i] = mac[i]
        assertArrayEquals(expected, p)
        assertEquals(102, p.size)
    }

    @Test fun only_a_colon_separated_mac_is_taken() {
        assertArrayEquals(byteArrayOf(-86, -69, -52, -35, -18, -1), WakeOnLan.parseMac("AA:BB:CC:DD:EE:FF"))
        for (bad in listOf("", "AA:BB:CC:DD:EE", "AA:BB:CC:DD:EE:FF:00", "AA-BB-CC-DD-EE-FF", "AABBCCDDEEFF", "GG:BB:CC:DD:EE:FF",
            " AA:BB:CC:DD:EE:FF", "AA:BB:CC:DD:EE:FF\n", "A:BB:CC:DD:EE:FFF", "00:00:00:00:00:00", "AA:BB:CC:DD:EE:F\u0000"))
            assertNull(bad, WakeOnLan.parseMac(bad))
        assertNull(WakeOnLan.packet("not a mac"))
    }

    /** The PC moved within the network: the address it answered at last comes first, and the packet still goes to that network's broadcast. */
    @Test fun it_still_reaches_a_pc_whose_address_changed() {
        val pc = SavedPc(listOf("192.168.100.113"), 47913, "F", "id", "token", "PC", "0A:1B:2C:3D:4E:5F").answeredAt("192.168.100.110")
        assertEquals(listOf("192.168.100.110", "192.168.100.113"), pc.hosts)
        assertEquals("192.168.100.255", WakeOnLan.targets(listOf(LocalNet("192.168.100.37", 24)), pc.hosts)[0].second)
        // another network altogether: the packet follows the PC there
        assertEquals("10.0.7.255", WakeOnLan.targets(listOf(LocalNet("10.0.7.5", 24)), pc.answeredAt("10.0.7.9").hosts)[0].second)
        assertEquals(4, (1..9).fold(pc) { p, i -> p.answeredAt("10.0.0.$i") }.hosts.size)
        assertEquals("token", pc.token) // the pairing itself is untouched
    }

    @Test fun it_goes_to_the_broadcast_of_the_network_that_holds_the_pc_and_to_255_255_255_255_only() {
        val nets = listOf(LocalNet("192.168.1.37", 24), LocalNet("10.20.0.5", 16), LocalNet("100.64.3.2", 10), LocalNet("192.168.1.99", 32))
        assertEquals(listOf("192.168.1.37" to "192.168.1.255", "192.168.1.37" to "255.255.255.255"), WakeOnLan.targets(nets, listOf("192.168.1.20")))
        // a /22: the broadcast is the network's last address, not the /24's
        assertEquals("172.16.7.255", WakeOnLan.targets(listOf(LocalNet("172.16.5.9", 22)), listOf("172.16.6.1"))[0].second)
        // the phone isn't on the PC's network (mobile data, another Wi-Fi): only the limited broadcast, from no particular address
        assertEquals(listOf(null to "255.255.255.255"), WakeOnLan.targets(nets, listOf("192.168.50.2")))
        assertEquals(listOf(null to "255.255.255.255"), WakeOnLan.targets(emptyList(), listOf("192.168.1.20")))
        // a public "PC address" saved somehow never makes a target
        assertEquals(listOf(null to "255.255.255.255"), WakeOnLan.targets(listOf(LocalNet("100.64.3.2", 10)), listOf("100.64.0.1")))
    }
}
