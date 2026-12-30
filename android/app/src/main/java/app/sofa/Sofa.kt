package app.sofa

import android.app.Application
import android.app.UiModeManager
import android.content.Context
import android.content.Intent
import android.content.pm.ApplicationInfo
import android.content.pm.PackageManager
import android.content.res.Configuration
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import app.sofa.link.Finder
import app.sofa.link.Found
import app.sofa.link.Laptop
import app.sofa.link.Line
import app.sofa.link.Memory
import app.sofa.link.WrongLaptop
import app.sofa.link.hex
import app.sofa.link.random
import app.sofa.link.sha
import app.sofa.link.unhex
import app.sofa.mirror.Mirror
import org.json.JSONArray
import org.json.JSONObject
import kotlin.concurrent.thread

class SofaApp : Application() { override fun onCreate() { super.onCreate(); Sofa.begin(this) } }

data class Cmd(val id: String, val name: String, val color: String, val icon: String, val link: String, val steps: List<String>)
data class Seat(val id: String, val name: String, val kind: String, val online: Boolean)
data class Run(val id: String, val command: String, val name: String, val state: String, val doing: String, val why: String, val ask: String, val question: String, val step: Int, val total: Int) { val busy get() = state == "running" || state == "asking" }
data class Pair6(val name: String, val number: String, val mine: Boolean)
enum class Place { Welcome, Home, Live }

/** Everything the screens show, in one place. The screens only read this and call the functions below. */
object Sofa {
    lateinit var app: Application; lateinit var memory: Memory
    val main = Handler(Looper.getMainLooper())
    var tv = false; private set

    var place by mutableStateOf(Place.Welcome)
    var laptop by mutableStateOf<Laptop?>(null)
    var online by mutableStateOf(false)
    var trouble by mutableStateOf<String?>(null)
    var commands by mutableStateOf(listOf<Cmd>())
    var seats by mutableStateOf(listOf<Seat>())
    var control by mutableStateOf(true)
    var run by mutableStateOf<Run?>(null)
    var screen by mutableStateOf("me") // where a command is shown: "me" or the id of a TV
    var hands by mutableStateOf(false) // this phone holds the laptop's mouse and keys
    var casting by mutableStateOf(false) // a TV shows the laptop, and this phone is the remote
    var opened = "" // the command that opened the live view, until the laptop answers
    var arrange by mutableStateOf(false) // open the control screen ready to be rearranged
    var note by mutableStateOf<String?>(null)
    var look by mutableStateOf("evening")
    var light by mutableStateOf("ice") // the colour of light people choose
    var pairing by mutableStateOf<Pair6?>(null)
    var asks by mutableStateOf<String?>(null) // the laptop asks to see this phone
    var openUrl by mutableStateOf<String?>(null)

    fun begin(a: Application) {
        app = a; memory = Memory(a); laptop = memory.laptop; look = memory.look; light = memory.light; screen = memory.screen
        tv = (a.getSystemService(Context.UI_MODE_SERVICE) as UiModeManager).currentModeType == Configuration.UI_MODE_TYPE_TELEVISION || a.packageManager.hasSystemFeature(PackageManager.FEATURE_LEANBACK) ||
            (a.applicationInfo.flags and ApplicationInfo.FLAG_DEBUGGABLE != 0 && Settings.Global.getInt(a.contentResolver, "sofa_tv", 0) == 1) // to try the TV look on a pretend phone
        commands = commandsFrom(runCatching { JSONArray(memory.commands) }.getOrDefault(JSONArray()))
        place = if (laptop == null) Place.Welcome else Place.Home
    }
    fun ui(block: () -> Unit) { if (Looper.myLooper() == Looper.getMainLooper()) block() else main.post(block) }
    fun say(text: String) = ui { note = text }

    // ---- Staying connected while the app is open
    @Volatile private var line: Line? = null; @Volatile private var wanted = false; private var keeper: Thread? = null; private val gate = Object()
    var visible = false; private set
    fun wake() { visible = true; main.removeCallbacks(rest); wanted = true; synchronized(gate) { gate.notifyAll(); if (keeper?.isAlive != true) keeper = thread(name = "sofa-keeper", isDaemon = true) { keep() } } }
    private val rest = Runnable { if (!Mirror.on) { wanted = false; line?.close() } }
    /** When the app leaves the screen, the line closes shortly after, to save battery. */
    fun sleep() { visible = false; main.removeCallbacks(rest); main.postDelayed(rest, 15000) }

    private fun keep() {
        var fails = 0
        while (wanted) {
            val l = laptop
            if (l == null) { synchronized(gate) { gate.wait(1000) }; continue }
            try {
                val c = Line.open(l.host, l.port, l.pin); line = c
                try {
                    c.send("hello", "id" to memory.me, "token" to l.token)
                    fails = 0
                    while (true) { val m = c.readText(); main.post { if (line === c) got(m) } }
                } finally { c.close(); if (line === c) line = null }
            } catch (e: Exception) {
                val wrong = generateSequence(e as Throwable?) { it.cause }.any { it is WrongLaptop }
                main.post { online = false; if (run?.busy == true) run = null; if (wrong) trouble = "A different laptop answered. For your safety I did not connect." }
            }
            if (!wanted) break
            // The laptop may have a new address since last time. Ask the network where it is now.
            fails++
            if (fails > 0) runCatching { Finder.look(900) { f -> val now = laptop; if (now != null && f.id == now.id && (f.host != now.host || f.port != now.port)) { val moved = now.copy(host = f.host, port = f.port); memory.laptop = moved; laptop = moved } } }
            synchronized(gate) { gate.wait(minOf(4000L, 250L * fails)) }
        }
    }
    fun send(type: String, vararg fields: Pair<String, Any?>): Boolean { val l = line; if (l == null || !online) return false; l.send(type, *fields); return true }

    private fun commandsFrom(a: JSONArray) = (0 until a.length()).mapNotNull { a.optJSONObject(it) }.map { c -> val s = c.optJSONArray("steps") ?: JSONArray(); Cmd(c.optString("id"), c.optString("name"), c.optString("color"), c.optString("icon"), c.optString("link"), (0 until s.length()).map(s::optString)) }

    private fun got(m: JSONObject) {
        when (m.optString("t")) {
            "welcome" -> {
                online = true; trouble = null; control = m.optBoolean("control", true)
                if (hands && control) send("hands", "on" to true) else hands = false // back after a short break
                val d = m.optJSONArray("devices") ?: JSONArray()
                seats = (0 until d.length()).map(d::getJSONObject).map { Seat(it.optString("id"), it.optString("name"), it.optString("kind"), it.optBoolean("online")) }.filter { it.id != memory.me }
                if (screen != "me" && seats.none { it.id == screen && it.kind == "tv" }) showOn("me")
                laptop?.let { l -> val n = m.optString("name", l.name); if (n != l.name) { val v = l.copy(name = n); memory.laptop = v; laptop = v } }
                take(m.optJSONArray("commands"))
            }
            "commands" -> take(m.optJSONArray("commands"))
            "run" -> {
                val r = Run(m.optString("id"), m.optString("command"), m.optString("name"), m.optString("state"), m.optString("doing"), m.optString("why"), m.optString("ask"), m.optString("q"), m.optInt("step"), m.optInt("total"))
                run = r; opened = ""
                if (!r.busy) main.postDelayed({ if (run?.id == r.id) run = null }, if (r.state == "failed") 6000 else 2600)
            }
            "oops" -> { note = m.optString("why"); if (casting || opened.isNotEmpty() && run?.busy != true) { casting = false; leaveLive() } }
            "off" -> { hands = false; note = m.optString("why"); if (m.optBoolean("stop")) leaveLive() } // the laptop takes its mouse back
            "show" -> if (m.optBoolean("off")) leaveLive() else place = Place.Live
            "open" -> openUrl = m.optString("url")
            "no" -> if (m.optString("why") == "unknown") forget("This phone was removed on the laptop. Add it again to use it.")
            "removed" -> forget("This phone was removed on the laptop.")
            "mirror" -> if (m.optBoolean("on")) { if (Mirror.on) Mirror.hello() else { Mirror.wanted = true; asks = m.optString("from") } } else { asks = null; Mirror.wanted = false; Mirror.stop() }
            "touch", "nav", "type", "press", "wheel" -> Mirror.handle(m)
        }
    }
    private fun take(a: JSONArray?) { if (a == null) return; commands = commandsFrom(a); memory.commands = a.toString() }

    // ---- What people can do
    fun showOn(id: String) { screen = id; memory.screen = id; casting = false }
    val tvName get() = seats.firstOrNull { it.id == screen }?.name
    /** Runs a command. It shows on this phone, or on the TV when that is chosen. */
    fun press(c: Cmd) {
        if (!online) { say("Your laptop isn’t reachable right now"); return }
        if (screen != "me") casting = true
        if (place != Place.Live) opened = c.id
        send("run", "id" to c.id, "on" to if (screen == "me") "" else screen); place = Place.Live
    }
    fun wholeLaptop() {
        if (!online) { say("Your laptop isn’t reachable right now"); return }
        if (screen != "me") casting = send("show", "on" to screen)
        opened = ""; place = Place.Live
    }
    fun tvOff() { if (screen != "me") send("show", "on" to screen, "off" to true); casting = false; leaveLive() }
    /** Moves the mouse or presses keys on the laptop. The laptop shows its owner that a phone is doing this. */
    fun act(type: String, vararg fields: Pair<String, Any?>) {
        if (!online) return
        if (control && !hands) { hands = true; send("hands", "on" to true) }
        send(type, *fields)
    }
    fun answer(choice: String? = null, text: String? = null) { val r = run ?: return; send("answer", "q" to r.question, "choice" to choice, "text" to text) }
    fun stopRun() { send("stop") }
    fun leaveLive() { if (place == Place.Live) place = Place.Home; if (hands) send("hands", "on" to false); hands = false; arrange = false; opened = "" }

    // ---- Films and shows open in their own app
    private val streams = listOf("hotstar.com" to "Hotstar", "netflix.com" to "Netflix", "primevideo.com" to "Prime Video", "sonyliv.com" to "SonyLIV", "zee5.com" to "ZEE5", "jiocinema.com" to "JioCinema", "disneyplus.com" to "Disney+")
    fun streamOf(c: Cmd): String? { val host = runCatching { Uri.parse(c.link).host }.getOrNull() ?: return null; return streams.firstOrNull { host == it.first || host.endsWith("." + it.first) }?.second }
    fun openHere(url: String): Boolean {
        val u = Uri.parse(url); if (u.scheme != "https") return false
        return runCatching { app.startActivity(Intent(Intent.ACTION_VIEW, u).addCategory(Intent.CATEGORY_BROWSABLE).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }.isSuccess
    }

    // ---- Adding a laptop: both screens show the same number, and both people say yes
    @Volatile private var pairLine: Line? = null
    fun pair(host: String, port: Int) {
        trouble = null
        thread(name = "sofa-pair", isDaemon = true) {
            var c: Line? = null
            try {
                c = Line.open(host, port, null); pairLine = c
                val fp = c.fingerprint.unhex(); val me = memory.me
                c.timeout(10000)
                c.send("pair", "id" to me, "name" to memory.myName, "kind" to if (tv) "tv" else "phone")
                val promise = c.readText()
                if (promise.optString("t") != "commit") { stopPair(when (promise.optString("why")) { "closed" -> "On the laptop, open Sofa and press “Add your phone or TV” first."; "busy" -> "The laptop is adding another phone right now."; else -> "The laptop said no." }); return@thread }
                val mine = random(32); c.send("nonce", "n" to mine.hex())
                val theirs = c.readText().optString("n").takeIf { it.length == 64 }?.unhex() ?: throw IllegalStateException()
                // The laptop promised its secret before it saw ours, so nobody in between can cheat the number.
                check(sha(theirs, fp, me.toByteArray()).hex() == promise.optString("c")) { "promise broken" }
                val h = sha("sofa-pair".toByteArray(), fp, me.toByteArray(), theirs, mine)
                val n = (((h[0].toLong() and 255) shl 24) or ((h[1].toLong() and 255) shl 16) or ((h[2].toLong() and 255) shl 8) or (h[3].toLong() and 255)) % 1000000
                val number = "%06d".format(n).let { it.take(3) + " " + it.drop(3) }
                main.post { pairing = Pair6("", number, false) }
                c.timeout(125000)
                val last = c.readText()
                if (last.optString("t") != "paired") { stopPair(if (last.optString("why").isNotEmpty()) last.optString("why") else "Not added."); return@thread }
                val l = Laptop(last.getString("id"), last.optString("name"), host, port, c.fingerprint, last.getString("token"))
                main.post { memory.laptop = l; laptop = l; pairing = null; commands = emptyList(); place = Place.Home; wake() }
            } catch (e: Exception) { stopPair(if (c == null) "I can’t reach that laptop. Are both on the same Wi-Fi?" else "That didn’t work. Please try again.") } finally { c?.close(); pairLine = null }
        }
    }
    private fun stopPair(why: String) = main.post { pairing = null; trouble = why }
    fun sayMatch() { pairLine?.send("match"); pairing = pairing?.copy(mine = true) }
    fun cancelPair() { pairLine?.close(); pairing = null; trouble = null }
    fun forget(why: String? = null) { line?.close(); Mirror.stop(); memory.laptop = null; laptop = null; online = false; commands = emptyList(); seats = emptyList(); run = null; showOn("me"); hands = false; casting = false; place = Place.Welcome; trouble = why }
}
