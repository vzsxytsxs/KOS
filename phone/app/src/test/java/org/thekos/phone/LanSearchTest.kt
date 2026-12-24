package org.thekos.phone

import android.net.NetworkCapabilities
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class LanSearchTest {
    @Test fun a_home_network_is_all_its_other_addresses() {
        val hosts = LanSearch.hosts(LocalNet("192.168.100.37", 24))
        assertEquals(253, hosts.size)
        assertEquals("192.168.100.1", hosts.first())
        assertEquals("192.168.100.254", hosts.last())
        assertFalse("192.168.100.37" in hosts) // the phone itself
    }

    @Test fun of_a_larger_network_only_the_phones_own_24() {
        for (prefix in listOf(8, 16, 22, 23)) {
            val hosts = LanSearch.hosts(LocalNet("10.20.31.5", prefix))
            assertEquals(253, hosts.size)
            assertTrue(hosts.all { it.startsWith("10.20.31.") })
        }
    }

    @Test fun a_smaller_network_is_only_its_own_addresses() {
        assertEquals((65..126).filter { it != 70 }.map { "192.168.1.$it" }, LanSearch.hosts(LocalNet("192.168.1.70", 26)))
        assertEquals(listOf("192.168.1.2"), LanSearch.hosts(LocalNet("192.168.1.1", 30)))
    }

    @Test fun never_outside_a_private_network() {
        for (net in listOf(LocalNet("100.64.3.2", 24), LocalNet("8.8.8.8", 24), LocalNet("", 24), LocalNet("192.168.1.2", 32), LocalNet("192.168.1.2", 0)))
            assertEquals(net.toString(), emptyList<String>(), LanSearch.hosts(net))
    }

    @Test fun never_on_mobile_data_or_a_vpn() {
        val wifi = NetworkCapabilities.TRANSPORT_WIFI
        val cable = NetworkCapabilities.TRANSPORT_ETHERNET
        val mobile = NetworkCapabilities.TRANSPORT_CELLULAR
        val vpn = NetworkCapabilities.TRANSPORT_VPN
        fun lan(vararg transports: Int) = LanSearch.isLan { it in transports }
        assertTrue(lan(wifi))
        assertTrue(lan(cable))
        assertFalse(lan(mobile))
        assertFalse(lan(wifi, mobile))
        assertFalse(lan(wifi, vpn))
        assertFalse(lan(NetworkCapabilities.TRANSPORT_BLUETOOTH))
        assertFalse(lan())
    }

    /** No answer and "removed" say different things: only the second one, said by the PC, asks to pair again. */
    @Test fun silence_never_asks_to_pair_again_and_a_removed_phone_does() {
        for (error in listOf("expired", "auth")) assertTrue(pairingEnded(Ended.Refused, error))
        for (error in listOf("full", "bad-request", null)) assertFalse(pairingEnded(Ended.Refused, error))
        for (how in listOf(Ended.Lost, Ended.Closed)) assertFalse(pairingEnded(how, "auth"))
        for ((file, pair) in listOf(StringsXml.EN to "pair", StringsXml.PT to "pare")) {
            val texts = StringsXml.read(file)
            assertTrue(pair in texts["msg_access_ended"]!!.lowercase())
            for (name in listOf("missing_title", "missing_help", "missing_no_wifi", "missing_search", "link_searching", "wake_help"))
                assertFalse("$name: ${texts[name]}", pair in texts[name]!!.lowercase())
        }
    }

    @Test fun searches_wait_longer_each_time_and_a_reset_searches_at_once() {
        val p = SearchPacer()
        var now = 5_000L
        val waits = (1..6).map {
            assertTrue(p.due(now))
            p.missed(now)
            val from = now
            while (!p.due(now)) now += 1000
            now - from
        }
        assertEquals(listOf(10_000L, 20_000L, 40_000L, 80_000L, 120_000L, 120_000L), waits)
        p.missed(now)
        assertFalse(p.due(now))
        p.reset()
        assertTrue(p.due(now))
        p.missed(now)
        assertTrue(p.due(now + 10_000)) // from the start again
    }
}
