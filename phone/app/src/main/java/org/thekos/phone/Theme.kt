package org.thekos.phone

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.sp

/**
 * The app's whole look (docs/phone-app.md, Design): one action colour (green: on, active), one warning colour (amber), three greys for
 * surfaces, Regular and Bold only, four text sizes, Roboto (the system font). Every colour, size and weight the screens use comes from
 * here; DesignRulesTest fails on any other.
 */
object Kos {
    val Bg = Color(0xFF0A0A0B)
    val S1 = Color(0xFF141416)
    val S2 = Color(0xFF1C1C1F)
    val S3 = Color(0xFF2A2A2E)
    val Text = Color(0xFFF2F2F3)
    val Muted = Color(0xFF8C8C93)
    val Go = Color(0xFF3DDC84)
    val OnGo = Color(0xFF06210F)
    val Warn = Color(0xFFF0B24A)
    /** Inside the terminal only. */
    val TermBg = Color(0xFF000000)
    val TermText = Color(0xFFD9D9D9)

    /** The four text sizes: body, emphasis, titles, the big FPS. */
    val Small = 14.sp
    val Body = 16.sp
    val Title = 20.sp
    val Big = 40.sp

    val Regular = FontWeight.Normal
    val Bold = FontWeight.Bold

    /** Monospace, for the terminal's output and input only. */
    val TermFont = FontFamily.Monospace

    /** Colours a device's light can be set to (the device's colour, not the app's). */
    val Swatches = listOf(0xFFFFFF, 0xFF3B30, 0xFF9500, 0xFFD60A, 0x3DDC84, 0x0A84FF, 0xBF5AF2)
    fun swatch(rgb: Int) = Color(0xFF000000 or (rgb.toLong() and 0xFFFFFF))
}

private fun style(size: androidx.compose.ui.unit.TextUnit, bold: Boolean = false) =
    TextStyle(fontFamily = FontFamily.Default, fontWeight = if (bold) Kos.Bold else Kos.Regular, fontSize = size, color = Color.Unspecified)

/** Material's own components (buttons, switches, sheets, fields) take these: every style is one of the four sizes, Regular or Bold. */
private val KosTypography = Typography(
    displayLarge = style(Kos.Big, true), displayMedium = style(Kos.Big, true), displaySmall = style(Kos.Big, true),
    headlineLarge = style(Kos.Title, true), headlineMedium = style(Kos.Title, true), headlineSmall = style(Kos.Title, true),
    titleLarge = style(Kos.Title, true), titleMedium = style(Kos.Body, true), titleSmall = style(Kos.Small, true),
    bodyLarge = style(Kos.Body), bodyMedium = style(Kos.Small), bodySmall = style(Kos.Small),
    labelLarge = style(Kos.Small, true), labelMedium = style(Kos.Small, true), labelSmall = style(Kos.Small, true),
)

@Composable
fun KosTheme(content: @Composable () -> Unit) = MaterialTheme(
    colorScheme = darkColorScheme(
        primary = Kos.Go, onPrimary = Kos.OnGo, secondary = Kos.Text, onSecondary = Kos.Bg,
        background = Kos.Bg, onBackground = Kos.Text, surface = Kos.S1, onSurface = Kos.Text, surfaceVariant = Kos.S2, onSurfaceVariant = Kos.Muted,
        surfaceContainerLow = Kos.S1, surfaceContainer = Kos.S1, surfaceContainerHigh = Kos.S2, surfaceContainerHighest = Kos.S3,
        outline = Kos.Muted, outlineVariant = Kos.S3, error = Kos.Warn, onError = Kos.Bg,
    ),
    typography = KosTypography, content = content,
)
