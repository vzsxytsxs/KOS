package org.thekos.phone

import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

/** Every library the APK carries is named, with its version, in assets/third-party.txt, which also holds the Apache License 2.0 text. */
class LicencesTest {
    private val notice = File("src/main/assets/third-party.txt").readText()

    @Test fun every_shipped_library_version_is_in_the_notice() {
        val coordinate = Regex("\"([\\w.\\-]+):([\\w.\\-]+):([\\w.\\-]+)\"")
        val shipped = File("build.gradle.kts").readLines()
            .filter { !it.trimStart().startsWith("testImplementation") && !it.trimStart().startsWith("//") }
            .flatMap { line -> coordinate.findAll(line).map { it.groupValues } }
        assertTrue("no dependency found", shipped.size >= 5)
        for ((all, _, artifact, version) in shipped) assertTrue("$all is missing from the notice", notice.contains(version))
        val kotlin = Regex("kotlin[^\\n]*version \"([\\d.]+)\"").find(File("../build.gradle.kts").readText())!!.groupValues[1]
        assertTrue("Kotlin $kotlin is missing from the notice", notice.contains("Kotlin standard library $kotlin"))
    }

    @Test fun the_notice_holds_the_whole_Apache_license() {
        assertTrue(notice.contains("Apache License\n                           Version 2.0, January 2004"))
        assertTrue(notice.contains("4. Redistribution."))
        assertTrue(notice.contains("END OF TERMS AND CONDITIONS"))
    }
}
