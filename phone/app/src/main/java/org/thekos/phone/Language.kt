package org.thekos.phone

import android.app.Activity
import android.content.Context
import android.content.res.Configuration
import androidx.annotation.StringRes
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import java.util.Locale

/**
 * The app's language: English unless the user picks Portuguese (Brazil) here, whatever the phone's language is. Kept in the app's own
 * preferences ("settings", not "pc": forgetting the PC keeps it).
 */
object Language {
    private const val FILE = "settings"
    private const val KEY = "language"
    const val PT = "pt-BR"

    fun isPortuguese(context: Context) = context.getSharedPreferences(FILE, Context.MODE_PRIVATE).getString(KEY, "en") == PT

    fun set(context: Context, portuguese: Boolean) =
        context.getSharedPreferences(FILE, Context.MODE_PRIVATE).edit().putString(KEY, if (portuguese) PT else "en").commit()

    /** [context] with the app's language in place of the phone's (English is set too, so a Portuguese phone still gets English). */
    fun wrap(context: Context): Context = context.createConfigurationContext(delta(isPortuguese(context)))

    /** A delta (the no-argument Configuration is unset): only the locale is overridden, font scale and the rest stay the phone's. */
    fun delta(portuguese: Boolean) = Configuration().apply { setLocale(if (portuguese) Locale.forLanguageTag(PT) else Locale.ENGLISH) }
}

/** An app text by id with its arguments: Context.getString in the app, the strings.xml files in the JVM tests. */
fun interface Res {
    fun s(@StringRes id: Int, vararg args: Any): String
}

/** Without arguments the text isn't formatted (as stringResource), so a lone "%" stays as written. */
fun Context.res() = Res { id, args -> if (args.isEmpty()) getString(id) else getString(id, *args) }

@Composable
fun res(): Res {
    val context = LocalContext.current
    return remember(context) { context.res() }
}

/** Each language in its own name; a change is saved, then the screen is built again in it. */
@Composable
fun LanguageChoice(activity: Activity) {
    Section(stringResource(R.string.language))
    Seg(listOf(stringResource(R.string.language_en), stringResource(R.string.language_pt)), if (Language.isPortuguese(activity)) 1 else 0, perRow = 2) {
        Language.set(activity, it == 1)
        Quick.refresh(activity)
        activity.recreate()
    }
}
