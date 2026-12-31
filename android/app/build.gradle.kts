import java.util.Properties

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.plugin.compose")
}
android {
    namespace = "app.lanora"
    compileSdk { version = release(37) { minorApiLevel = 2 } }
    defaultConfig {
        applicationId = "app.lanora"
        minSdk = 26
        targetSdk = 36
        versionCode = 11
        versionName = "0.7.4"
    }
    // Keep android/key safe: phones only accept updates signed with the same key. README.md says how to make one.
    val secret = Properties().apply { rootProject.file("key/lanora.properties").takeIf { it.exists() }?.inputStream()?.use { load(it) } ?: logger.warn("No android/key/lanora.properties: the app cannot be signed. See README.md.") }
    signingConfigs { create("lanora") { storeFile = rootProject.file("key/lanora.keystore"); storePassword = secret.getProperty("password"); keyAlias = secret.getProperty("alias"); keyPassword = secret.getProperty("password") } }
    // "home" is the app people download. "tap" also lets the laptop click on the phone; it needs Android's
    // Accessibility, and Play Protect blocks browser downloads with that, so it is installed by USB cable.
    flavorDimensions += "kind"
    productFlavors { create("home") { dimension = "kind"; isDefault = true }; create("tap") { dimension = "kind" } }
    buildTypes {
        debug { signingConfig = signingConfigs.getByName("lanora") }
        release { isMinifyEnabled = true; isShrinkResources = true; proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt")); signingConfig = signingConfigs.getByName("lanora") }
    }
    buildFeatures { compose = true }
    compileOptions { sourceCompatibility = JavaVersion.VERSION_17; targetCompatibility = JavaVersion.VERSION_17 }
    lint { checkReleaseBuilds = false }
}
dependencies {
    implementation(platform("androidx.compose:compose-bom:2026.12.00"))
    implementation("androidx.compose.foundation:foundation")
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.animation:animation")
    implementation("androidx.activity:activity-compose:1.13.1")
    implementation("androidx.core:core-ktx:1.20.0")
}
