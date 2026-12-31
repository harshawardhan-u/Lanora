plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.plugin.compose")
}
android {
    namespace = "app.sofa"
    compileSdk { version = release(37) { minorApiLevel = 2 } }
    defaultConfig {
        applicationId = "app.sofa"
        minSdk = 26
        targetSdk = 36
        versionCode = 6
        versionName = "0.6"
    }
    // Keep android/key/sofa.keystore safe: phones only accept updates signed with the same key. Make a private one before giving the app to the public.
    signingConfigs { create("sofa") { storeFile = rootProject.file("key/sofa.keystore"); storePassword = "android"; keyAlias = "androiddebugkey"; keyPassword = "android" } }
    // "home" is the app people download. "tap" also lets the laptop click on the phone; it needs Android's
    // Accessibility, and Play Protect blocks browser downloads with that, so it is installed by USB cable.
    flavorDimensions += "kind"
    productFlavors { create("home") { dimension = "kind"; isDefault = true }; create("tap") { dimension = "kind" } }
    buildTypes {
        debug { signingConfig = signingConfigs.getByName("sofa") }
        release { isMinifyEnabled = true; isShrinkResources = true; proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt")); signingConfig = signingConfigs.getByName("sofa") }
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
