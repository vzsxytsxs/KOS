package org.thekos.phone

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

/**
 * The design rules, read from the app's own source: colours only from Theme.kt (one action colour, one warning colour, three greys),
 * Regular and Bold only, four text sizes, monospace only in the terminal.
 */
class DesignRulesTest {
    private val sources = File("src/main/java/org/thekos/phone").listFiles { f -> f.extension == "kt" }!!.associate { it.name to it.readText() }

    /** The source without comments, so a rule written in a comment doesn't count. */
    private fun code(text: String) = text.replace(Regex("/\\*[\\s\\S]*?\\*/"), "").lines().joinToString("\n") { it.substringBefore("//") }

    @Test fun colours_come_only_from_the_theme() {
        val literal = Regex("""Color\(0x|Color\.(White|Black|Gray|LightGray|DarkGray|Red|Green|Blue|Yellow|Cyan|Magenta)\b""")
        for ((name, text) in sources) if (name != "Theme.kt") assertTrue("$name has its own colour: ${literal.find(code(text))?.value}", literal.find(code(text)) == null)
        val theme = code(sources.getValue("Theme.kt"))
        // the palette: background, three surfaces, text, muted text, green with its text, amber, and the terminal's black and grey
        assertEquals(11, Regex("""val \w+ = Color\(0x""").findAll(theme).count())
    }

    @Test fun only_regular_and_bold() {
        val weight = Regex("""FontWeight\.(\w+)""")
        for ((name, text) in sources) for (m in weight.findAll(code(text)))
            assertTrue("$name uses ${m.value}", m.groupValues[1] in setOf("Normal", "Bold"))
    }

    @Test fun four_text_sizes() {
        val sizes = sources.values.flatMap { Regex("""(\d+)\.sp""").findAll(code(it)).map { m -> m.groupValues[1].toInt() } }.toSet()
        assertEquals(setOf(14, 16, 20, 40), sizes)
        for ((name, text) in sources) if (name != "Theme.kt") assertTrue("$name sets a size of its own", !Regex("""\d+\.sp""").containsMatchIn(code(text)))
    }

    @Test fun monospace_only_in_the_terminal() {
        for ((name, text) in sources) {
            val c = code(text)
            if (name != "Theme.kt") assertTrue("$name names a font family", !c.contains("FontFamily.Monospace"))
            if (name != "Terminal.kt" && name != "Theme.kt") assertTrue("$name uses the terminal's font", !c.contains("TermFont"))
        }
    }

    @Test fun no_old_material_text_styles_or_dividers() {
        for ((name, text) in sources) {
            val c = code(text)
            assertTrue("$name draws a divider", !c.contains("Divider"))
            assertTrue("$name uses Material's tabs (the bottom bar is the app's)", !Regex("""\bTabRow\b""").containsMatchIn(c))
        }
    }

    /** The widget is drawn by the home screen from XML, so its colours and sizes are written there: only the theme's. */
    @Test fun the_widget_has_only_the_theme_s_colours_and_sizes() {
        val theme = Regex("""Color\(0x(\w{8})\)""").findAll(sources.getValue("Theme.kt")).map { it.groupValues[1] }.toSet()
        val xml = listOf("layout/kos_widget", "drawable/widget_bg", "drawable/widget_button").joinToString("\n") { File("src/main/res/$it.xml").readText() }
        val colours = Regex("#(FF\\w{6})\\b").findAll(xml).map { it.groupValues[1] }.toSet()
        assertTrue("$colours", colours.size >= 4 && theme.containsAll(colours))
        assertEquals(setOf("14", "16"), Regex("""(\d+)sp"""").findAll(xml).map { it.groupValues[1] }.toSet())
    }
}
