package app.sofa.link

import android.content.Context
import android.os.Build
import android.provider.Settings
import org.json.JSONObject
import java.util.UUID

data class Laptop(val id: String, val name: String, val host: String, val port: Int, val pin: String, val token: String)

/** What this phone remembers: which laptop is yours, and how you like things. It stays on the phone and is never backed up. */
class Memory(private val context: Context) {
    private val p = context.getSharedPreferences("sofa", Context.MODE_PRIVATE)
    val me: String get() = p.getString("me", null) ?: UUID.randomUUID().toString().also { p.edit().putString("me", it).apply() }
    val myName: String get() = Settings.Global.getString(context.contentResolver, "device_name")?.takeIf { it.isNotBlank() } ?: Build.MODEL
    var laptop: Laptop?
        get() = p.getString("laptop", null)?.let { runCatching { JSONObject(it) }.getOrNull() }?.let { Laptop(it.getString("id"), it.getString("name"), it.getString("host"), it.getInt("port"), it.getString("pin"), it.getString("token")) }
        set(v) = p.edit().run { if (v == null) remove("laptop").remove("commands") else putString("laptop", JSONObject().put("id", v.id).put("name", v.name).put("host", v.host).put("port", v.port).put("pin", v.pin).put("token", v.token).toString()) }.apply()
    /** The last known commands, so the page is not empty while connecting. */
    var commands: String get() = p.getString("commands", "[]")!!; set(v) = p.edit().putString("commands", v).apply()
    var look: String get() = p.getString("look", "evening")!!; set(v) = p.edit().putString("look", v).apply()
    var light: String get() = p.getString("light", "ice")!!; set(v) = p.edit().putString("light", v).apply()
    /** How fast the pointer follows the finger, and whether the mouse pad has its two buttons. */
    var speed: Float get() = p.getFloat("speed", 1f); set(v) = p.edit().putFloat("speed", v).apply()
    var buttons: Boolean get() = p.getBoolean("buttons", true); set(v) = p.edit().putBoolean("buttons", v).apply()
    /** How often the mouse pad was opened, so its short explanation can go away once it is known. */
    var known: Int get() = p.getInt("known", 0); set(v) = p.edit().putInt("known", v).apply()
    /** Where the panels of the control screen are: one arrangement for upright, one for sideways. */
    fun deck(which: String) = p.getString("deck_$which", null)
    fun deck(which: String, value: String?) = p.edit().run { if (value == null) remove("deck_$which") else putString("deck_$which", value) }.apply()
    var screen: String get() = p.getString("screen", "me")!!; set(v) = p.edit().putString("screen", v).apply()
    var sound: Boolean get() = p.getBoolean("sound", true); set(v) = p.edit().putBoolean("sound", v).apply()
}
