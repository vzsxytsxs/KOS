package org.thekos.phone

import org.w3c.dom.Element
import java.io.File
import java.util.Locale
import javax.xml.parsers.DocumentBuilderFactory

/** The app's strings.xml files read on the JVM (android.jar has only stubs): each text by name, unescaped as Android reads it. */
object StringsXml {
    val EN = File("src/main/res/values/strings.xml")
    val PT = File("src/main/res/values-pt-rBR/strings.xml")

    /** Name to text, in file order; fails on another kind of resource, a name given twice or a quote Android would drop. */
    fun read(file: File): Map<String, String> {
        val root = DocumentBuilderFactory.newInstance().newDocumentBuilder().parse(file).documentElement
        val texts = LinkedHashMap<String, String>()
        for (i in 0 until root.childNodes.length) {
            val e = root.childNodes.item(i) as? Element ?: continue
            val name = e.getAttribute("name")
            check(e.tagName == "string") { "${file.path}: <${e.tagName} name=\"$name\"> isn't a kind these tests read" }
            val raw = e.textContent
            check(!Regex("""(?<!\\)["']""").containsMatchIn(raw)) { "${file.path}: $name has a quote without \\ (Android drops \" and refuses ')" }
            check(texts.put(name, unescape(raw)) == null) { "${file.path}: $name twice" }
        }
        return texts
    }

    /** Android's own escapes (the XML entities are already read): \n, \t, and \ before any other character. */
    private fun unescape(raw: String) = Regex("""\\(.)""").replace(raw) { when (val c = it.groupValues[1]) { "n" -> "\n"; "t" -> "\t"; else -> c } }

    /** R.string ids to their names, from the R class the tests are built with. */
    private val names by lazy { R.string::class.java.fields.associate { it.getInt(null) to it.name } }

    /** A [Res] over one file that formats as Context.getString does: only when there are arguments. */
    fun res(file: File): Res {
        val texts = read(file)
        return Res { id, args -> texts.getValue(names.getValue(id)).let { if (args.isEmpty()) it else String.format(Locale.US, it, *args) } }
    }

    val en by lazy { res(EN) }
}
