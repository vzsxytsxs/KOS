// KOS phone app (docs/phone-app.md). Built with Gradle 8.14.3 (no wrapper jar in the repository: CI and docs pin the version).
plugins {
    id("com.android.application") version "8.13.0" apply false
    id("org.jetbrains.kotlin.android") version "2.2.21" apply false
    id("org.jetbrains.kotlin.plugin.compose") version "2.2.21" apply false
    // Screenshots of the screens on the JVM (layoutlib), for tests only: nothing of it is in the APK.
    id("app.cash.paparazzi") version "1.3.5" apply false
}
