pluginManagement {
    repositories {
        google()
        mavenCentral()
        // The Portal keeps its own POMs of the Kotlin plugin markers (other bytes than Maven Central's, which verification-metadata.xml
        // pins): when Central doesn't answer for one, it must fail as missing, not come from here and fail verification.
        gradlePluginPortal { content { excludeGroupByRegex("org\\.jetbrains\\.kotlin.*") } }
    }
}
dependencyResolutionManagement {
    repositoriesMode.set(RepositoriesMode.FAIL_ON_PROJECT_REPOS)
    repositories {
        google()
        mavenCentral()
    }
}
rootProject.name = "kos-phone"
include(":app")
