package org.thekos.phone

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/**
 * English (values) and Portuguese (values-pt-rBR) hold the same texts: every name in both, Portuguese written (not the English copied)
 * except the names in [SAME], and the same format arguments, so a text never shows a hole or throws on format.
 */
class StringsXmlTest {
    companion object {
        /** Rightly the same in both languages: names, acronyms, words spelled alike, and each language in its own name. */
        val SAME = setOf(
            "app_name", "tab_pc", "tab_gamemode", "tab_deck", "tab_terminal", "language_en", "language_pt",
            "label_fps", "label_cpu", "label_gpu", "label_ram", "label_vram", "label_cpu_number", "device_dpi", "session_low1",
            "director_thread_id", "core_thread", "core_compositor", "sound_volume", "quick_gamemode",
        )
        private val ARG = Regex("""%(\d+\$)?[-#+0,(]*\d*(\.\d+)?[a-zA-Z]""")

        /** The format arguments of a text (%1$s, %d, %1$06X...), sorted; "%%" is a percent sign, not one. */
        fun args(text: String) = ARG.findAll(text.replace("%%", "")).map { it.value }.sorted().toList()

        /** A text that is formatted (it has arguments) can't hold a lone "%": String.format would throw on it. */
        fun lonePercent(text: String) = args(text).isNotEmpty() && ARG.replace(text.replace("%%", ""), "").contains('%')
    }

    private val en = StringsXml.read(StringsXml.EN)
    private val pt = StringsXml.read(StringsXml.PT)

    @Test fun both_languages_have_the_same_texts_with_the_same_arguments() {
        assertTrue("no English texts read", en.size > 100)
        val problems = buildList {
            for (k in en.keys - pt.keys) add("$k: missing in Portuguese")
            for (k in pt.keys - en.keys) add("$k: missing in English")
            for ((k, e) in en) {
                val p = pt[k] ?: continue
                if (p == e && k !in SAME) add("$k: the Portuguese is the English (\"$e\")")
                if (args(e) != args(p)) add("$k: arguments ${args(e)} in English, ${args(p)} in Portuguese")
                if (lonePercent(e)) add("$k: a lone % in the English (write %%)")
                if (lonePercent(p)) add("$k: a lone % in the Portuguese (write %%)")
            }
            for (k in SAME - en.keys) add("$k: on the same-in-both list but not a text any more")
        }
        assertTrue(problems.joinToString("\n"), problems.isEmpty())
    }

    @Test fun the_checks_catch_what_they_are_for() {
        assertEquals(listOf("%1\$d", "%2\$s"), args("%2\$s at %1\$d %% for 5 % of it"))
        assertEquals(listOf("%1\$06X"), args("Colour #%1\$06X"))
        assertTrue(lonePercent("load %1\$d %"))
        assertTrue(!lonePercent("1 % low")) // not formatted: shown as written
        assertTrue(!lonePercent("load %1\$d %%"))
    }

    @Test fun the_tests_read_the_texts_as_android_shows_them() {
        assertEquals("The PC's screenshot", en["shot_description"])
        assertEquals("CPU at 91 °C: it's running hot.", StringsXml.en.s(R.string.alert_cpu_hot, 91))
        assertEquals("1 % low", StringsXml.en.s(R.string.session_low1)) // no arguments: not formatted
        assertEquals("Brilho 40 %", StringsXml.res(StringsXml.PT).s(R.string.device_brightness, 40))
    }
}
