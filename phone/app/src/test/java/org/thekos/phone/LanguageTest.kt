package org.thekos.phone

import android.content.Context
import android.content.ContextWrapper
import android.content.SharedPreferences
import app.cash.paparazzi.DeviceConfig
import app.cash.paparazzi.Paparazzi
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test

/**
 * The app's own language choice on the JVM (Paparazzi's layoutlib for the real framework classes, no phone): the stored choice and
 * the locale delta Language.wrap applies. The phone itself is in Portuguese here, so English must be the app's choice, not the
 * phone's. layoutlib has no createConfigurationContext and picks resources by the device's locale only, so the texts read through
 * wrap are left to the test phone (the pt-rBR strings themselves: StringsXmlTest and the phone360_pt screenshots).
 */
class LanguageTest {
    @get:Rule val paparazzi = Paparazzi(deviceConfig = DeviceConfig.PIXEL_5.copy(locale = "pt-rBR"))

    @Test
    fun theAppsChoiceWinsOverThePhonesLanguage() {
        val context = WithPreferences(paparazzi.context)
        assertFalse(Language.isPortuguese(context)) // nothing chosen yet: English, though the phone is in Portuguese

        assertTrue(Language.set(context, true))
        assertEquals(mapOf("language" to "pt-BR"), context.files["settings"]!!.values) // the app's "settings" file, not the PC's
        assertTrue(Language.isPortuguese(context))

        Language.set(context, false)
        assertFalse(Language.isPortuguese(context))
        assertEquals(mapOf("language" to "en"), context.files["settings"]!!.values)
    }

    @Test
    fun theDeltaChangesOnlyTheLanguage() {
        val pt = Language.delta(true)
        assertEquals("pt-BR", pt.locales[0].toLanguageTag())
        assertEquals("en", Language.delta(false).locales[0].toLanguageTag())
        assertEquals(0f, pt.fontScale) // unset: the phone's font scale stays
    }


    /** layoutlib has no SharedPreferences: these keep strings in memory, per file name. */
    private class WithPreferences(base: Context) : ContextWrapper(base) {
        val files = mutableMapOf<String, Prefs>()
        override fun getSharedPreferences(name: String, mode: Int): SharedPreferences = files.getOrPut(name) { Prefs() }
    }

    private class Prefs : SharedPreferences {
        val values = mutableMapOf<String, String>()
        override fun getString(key: String, defValue: String?) = values[key] ?: defValue
        override fun edit(): SharedPreferences.Editor = object : SharedPreferences.Editor {
            val pending = mutableMapOf<String, String>()
            override fun putString(key: String, value: String?) = apply { if (value != null) pending[key] = value }
            override fun commit(): Boolean { values.putAll(pending); return true }
            override fun apply() { commit() }
            override fun putStringSet(key: String, values: MutableSet<String>?) = unsupported()
            override fun putInt(key: String, value: Int) = unsupported()
            override fun putLong(key: String, value: Long) = unsupported()
            override fun putFloat(key: String, value: Float) = unsupported()
            override fun putBoolean(key: String, value: Boolean) = unsupported()
            override fun remove(key: String) = unsupported()
            override fun clear() = unsupported()
        }
        override fun getAll(): MutableMap<String, *> = values
        override fun getStringSet(key: String, defValues: MutableSet<String>?) = unsupported()
        override fun getInt(key: String, defValue: Int) = unsupported()
        override fun getLong(key: String, defValue: Long) = unsupported()
        override fun getFloat(key: String, defValue: Float) = unsupported()
        override fun getBoolean(key: String, defValue: Boolean) = unsupported()
        override fun contains(key: String) = key in values
        override fun registerOnSharedPreferenceChangeListener(listener: SharedPreferences.OnSharedPreferenceChangeListener) = Unit
        override fun unregisterOnSharedPreferenceChangeListener(listener: SharedPreferences.OnSharedPreferenceChangeListener) = Unit
        private fun unsupported(): Nothing = throw UnsupportedOperationException("Language stores one string")
    }
}
