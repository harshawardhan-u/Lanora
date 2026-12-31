package app.lanora.link

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.net.wifi.WifiManager
import android.os.BatteryManager
import android.os.Build
import android.os.PowerManager
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.content.ContextCompat
import app.lanora.Lanora

/**
 * The Wi-Fi of a phone takes tiny naps to save battery. Each one holds the picture back for a moment, and movement stutters.
 * While the laptop's screen or the mouse pad is open, this asks the phone to stay awake. Nothing extra is sent.
 * It costs a little battery, so it can be switched off, and it rests by itself when the battery is low.
 */
object Radio {
    private const val LOW = 20 // percent
    private val lock by lazy {
        @Suppress("DEPRECATION") val mode = if (Build.VERSION.SDK_INT >= 29) WifiManager.WIFI_MODE_FULL_LOW_LATENCY else WifiManager.WIFI_MODE_FULL_HIGH_PERF
        (Lanora.app.applicationContext.getSystemService(Context.WIFI_SERVICE) as? WifiManager)?.createWifiLock(mode, "lanora:picture")?.apply { setReferenceCounted(false) }
    }
    private var wanted = false; private var seen = false; private var told = false; private var listening = false
    /** The battery is low and not charging, or the phone's own battery saver is on. */
    var low by mutableStateOf(false); private set

    /** The laptop's screen or the mouse pad opened or closed. */
    fun awake(on: Boolean) { wanted = on; set() }
    /** The app came to the front or went away. Behind other apps the Wi-Fi may nap as it likes. */
    fun front(on: Boolean) { seen = on; listen(on); set() }
    /** The switch in the settings. */
    fun smooth(on: Boolean) { Lanora.memory.smooth = on; set() }

    private fun set() {
        val on = wanted && seen && Lanora.memory.smooth
        if (on && low && !told) { told = true; Lanora.say("Saving battery, so movement may be less smooth") }
        runCatching { if (on && !low) lock?.acquire() else if (lock?.isHeld == true) lock?.release() }
    }

    private val battery = object : BroadcastReceiver() { override fun onReceive(c: Context, i: Intent) { measure(); set() } }
    private fun listen(on: Boolean) {
        if (Lanora.tv || on == listening) return
        listening = on; runCatching { if (on) { ContextCompat.registerReceiver(Lanora.app, battery, IntentFilter(Intent.ACTION_BATTERY_CHANGED).apply { addAction(PowerManager.ACTION_POWER_SAVE_MODE_CHANGED) }, ContextCompat.RECEIVER_NOT_EXPORTED); measure() } else Lanora.app.unregisterReceiver(battery) }
    }
    private fun measure() {
        val b = ContextCompat.registerReceiver(Lanora.app, null, IntentFilter(Intent.ACTION_BATTERY_CHANGED), ContextCompat.RECEIVER_NOT_EXPORTED)
        val most = b?.getIntExtra(BatteryManager.EXTRA_SCALE, 100) ?: 100; val now = b?.getIntExtra(BatteryManager.EXTRA_LEVEL, most) ?: most
        val running = b != null && b.getBooleanExtra(BatteryManager.EXTRA_PRESENT, true) && b.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0) == 0 && most > 0 && now * 100 <= LOW * most
        low = running || (Lanora.app.getSystemService(Context.POWER_SERVICE) as? PowerManager)?.isPowerSaveMode == true
    }
}
