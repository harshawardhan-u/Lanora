package app.lanora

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
import app.lanora.link.Finder
import app.lanora.link.Found
import app.lanora.link.Laptop
import app.lanora.link.Line
import app.lanora.link.Memory
import app.lanora.link.WrongLaptop
import app.lanora.link.hex
import app.lanora.link.random
import app.lanora.link.sha
import app.lanora.link.unhex
import app.lanora.mirror.Mirror
import org.json.JSONArray
import org.json.JSONObject
import kotlin.concurrent.thread

class LanoraApp : Application() { override fun onCreate() { super.onCreate(); Lanora.begin(this) } }

data class Cmd(val id: String, val name: String, val color: String, val icon: String, val link: String, val steps: List<String>)
data class Seat(val id: String, val name: String, val kind: String, val online: Boolean)
data class Run(val id: String, val command: String, val name: String, val state: String, val doing: String, val why: String, val ask: String, val question: String, val step: Int, val total: Int) { val busy get() = state == "running" || state == "asking" }
data class Pair6(val name: String, val number: String, val mine: Boolean)
enum class Place { Welcome, Home, Live }

/** Everything the screens show, in one place. The screens only read this and call the functions below. */
object Lanora {
    lateinit var app: Application; lateinit var memory: Memory
    val main = Handler(Looper.getMainLooper())
    var tv = false; private set

    var place by mutableStateOf(Place.Welcome)
    var laptop by mutableStateOf<Laptop?>(null) // the one in use
    var laptops by mutableStateOf(listOf<Laptop>()); private set // all that were added
    var adding by mutableStateOf(false) // looking for one more laptop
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
        app = a; memory = Memory(a); laptops = memory.laptops; laptop = laptops.firstOrNull { it.id == memory.current } ?: laptops.firstOrNull(); look = memory.look; light = memory.light; screen = memory.screen
        tv = (a.getSystemService(Context.UI_MODE_SERVICE) as UiModeManager).currentModeType == Configuration.UI_MODE_TYPE_TELEVISION || a.packageManager.hasSystemFeature(PackageManager.FEATURE_LEANBACK) ||
            (a.applicationInfo.flags and ApplicationInfo.FLAG_DEBUGGABLE != 0 && Settings.Global.getInt(a.contentResolver, "sofa_tv", 0) == 1) // to try the TV look on a pretend phone
        commands = remembered()
        place = if (laptop == null) Place.Welcome else Place.Home
    }
    fun ui(block: () -> Unit) { if (Looper.myLooper() == Looper.getMainLooper()) block() else main.post(block) }
    fun say(text: String) = ui { note = text }

    // ---- Staying connected while the app is open
    @Volatile private var line: Line? = null; @Volatile private var wanted = false; private var keeper: Thread? = null; private val gate = Object()
    var visible = false; private set
    private var window: Any? = null // the window of the app that is open now
    /** Opened again right after leaving, Android reports "opened" first and only then "the old one closed". That late news must not hang up on the new one. */
    fun shown(by: Any) { window = by; wake() }
    fun hidden(by: Any) { if (window !== by) return; window = null; leaveLive(); sleep() }
    private fun wake() { visible = window != null; main.removeCallbacks(rest); if (!visible) main.postDelayed(rest, 15000); wanted = true; synchronized(gate) { gate.notifyAll(); if (keeper?.isAlive != true) keeper = thread(name = "lanora-keeper", isDaemon = true) { keep() } }; main.post(beat) }
    private val rest = Runnable { if (!Mirror.on) { wanted = false; line?.close() } }
    /** Asks the laptop "still there?" while the app is open. Without an answer the line is dead, even if Android does not know it yet. */
    private val beat = object : Runnable { override fun run() { main.removeCallbacks(this); if (!wanted) return; if (visible && keeper?.isAlive != true) wake(); line?.send("ping"); main.postDelayed(this, 1200) } }
    /** When the app leaves the screen, the line closes shortly after, to save battery. */
    fun sleep() { visible = false; main.removeCallbacks(rest); main.postDelayed(rest, 15000) }

    private fun keep() {
        var fails = 0
        while (wanted) {
            val l = laptop
            if (l == null) { synchronized(gate) { gate.wait(1000) }; continue }
            try {
                val c = Line.open(l.host, l.port, l.pin); if (!synchronized(gate) { (laptop?.id == l.id).also { if (it) line = c } }) { c.close(); fails = 0; continue } // another laptop was chosen meanwhile
                try {
                    c.send("hello", "id" to memory.me, "token" to l.token)
                    fails = 0
                    while (true) { val m = c.readText(); if (m.optString("t") == "pong") c.timeout(4500) else main.post { if (line === c) got(m) } }
                } finally { c.close(); if (line === c) line = null }
            } catch (e: Exception) {
                val wrong = generateSequence(e as Throwable?) { it.cause }.any { it is WrongLaptop }
                main.post { online = false; if (run?.busy == true) run = null; if (wrong) trouble = "A different laptop answered. For your safety I did not connect." }
            }
            if (!wanted) break
            if (laptop?.id != l.id) { fails = 0; continue } // another laptop was chosen: go there at once
            // The laptop may have a new address since last time. Ask the network where it is now.
            fails++
            if (fails > 0) runCatching { Finder.look(900) { f -> val now = laptop; if (now != null && f.id == now.id && (f.host != now.host || f.port != now.port)) { val there = now.copy(host = f.host, port = f.port); main.post { store(there) } } } }
            synchronized(gate) { gate.wait(minOf(4000L, 250L * fails)) }
        }
    }
    /** Remembers what is new about a laptop: its name, or where it is in the network. */
    private fun store(l: Laptop) { laptops = if (laptops.any { it.id == l.id }) laptops.map { if (it.id == l.id) l else it } else laptops + l; memory.laptops = laptops; if (laptop?.id == l.id) laptop = l }
    private fun remembered() = laptop?.let { l -> commandsFrom(runCatching { JSONArray(memory.commands(l.id)) }.getOrDefault(JSONArray())) } ?: emptyList()
    fun send(type: String, vararg fields: Pair<String, Any?>): Boolean { val l = line; if (l == null || !online) return false; l.send(type, *fields); return true }

    private fun commandsFrom(a: JSONArray) = (0 until a.length()).mapNotNull { a.optJSONObject(it) }.map { c -> val s = c.optJSONArray("steps") ?: JSONArray(); Cmd(c.optString("id"), c.optString("name"), c.optString("color"), c.optString("icon"), c.optString("link"), (0 until s.length()).map(s::optString)) }

    private fun got(m: JSONObject) {
        when (m.optString("t")) {
            "welcome" -> {
                online = true; trouble = null; invite = null; control = m.optBoolean("control", true)
                if (hands && control) send("hands", "on" to true) else hands = false // back after a short break
                val d = m.optJSONArray("devices") ?: JSONArray()
                seats = (0 until d.length()).map(d::getJSONObject).map { Seat(it.optString("id"), it.optString("name"), it.optString("kind"), it.optBoolean("online")) }.filter { it.id != memory.me }
                if (screen != "me" && seats.none { it.id == screen && it.kind == "tv" }) showOn("me")
                laptop?.let { l -> val n = m.optString("name", l.name); if (n != l.name) { store(l.copy(name = n)) } }
                take(m.optJSONArray("commands"))
            }
            "commands" -> take(m.optJSONArray("commands"))
            "run" -> {
                val r = Run(m.optString("id"), m.optString("command"), m.optString("name"), m.optString("state"), m.optString("doing"), m.optString("why"), m.optString("ask"), m.optString("q"), m.optInt("step"), m.optInt("total"))
                run = r; opened = ""
                if (!r.busy) main.postDelayed({ if (run?.id == r.id) run = null }, if (r.state == "failed") 6000 else 2600)
            }
            "oops" -> { note = m.optString("why"); if (casting || opened.isNotEmpty() && run?.busy != true) { casting = false; leaveLive() } }
            "note" -> note = m.optString("why")
            "off" -> { hands = false; note = m.optString("why"); if (m.optBoolean("stop")) leaveLive() } // the laptop takes its mouse back
            "show" -> if (m.optBoolean("off")) leaveLive() else place = Place.Live
            "open" -> openUrl = m.optString("url")
            "no" -> if (m.optString("why") == "unknown") { val back = invite; invite = null; val same = laptop?.id == back?.id; forget("This phone was removed on the laptop. Add it again to use it."); if (back != null && same) join(back) }
            "removed" -> forget("This phone was removed on the laptop.")
            "mirror" -> if (m.optBoolean("on")) { if (Mirror.on) Mirror.hello() else { Mirror.wanted = true; asks = m.optString("from") } } else { asks = null; Mirror.wanted = false; Mirror.stop() }
            "touch", "nav", "type", "press", "wheel" -> Mirror.handle(m)
        }
    }
    private fun take(a: JSONArray?) { if (a == null) return; commands = commandsFrom(a); laptop?.let { memory.commands(it.id, a.toString()) } }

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
    fun act(type: String, vararg fields: Pair<String, Any?>): Boolean {
        if (!online) return false
        if (control && !hands) { hands = true; send("hands", "on" to true) }
        return send(type, *fields)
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
        thread(name = "lanora-pair", isDaemon = true) {
            var c: Line? = null
            try {
                c = Line.open(host, port, null); pairLine = c
                val fp = c.fingerprint.unhex(); val me = memory.me
                c.timeout(10000)
                c.send("pair", "id" to me, "name" to memory.myName, "kind" to if (tv) "tv" else "phone")
                val promise = c.readText()
                if (promise.optString("t") != "commit") { stopPair(when (promise.optString("why")) { "closed" -> "On the laptop, open Lanora and press “Add” first."; "busy" -> "The laptop is adding another phone right now."; else -> "The laptop said no." }); return@thread }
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
                main.post { pairing = null; memory.commands(l.id, null); store(l); use(l) }
            } catch (e: Exception) { if (c == null || pairLine === c) stopPair(if (c == null) "I can’t reach that laptop. Are both on the same Wi-Fi?" else "That didn’t work. Please try again.") } finally { c?.close(); if (pairLine === c) pairLine = null }
        }
    }
    /** The code on a laptop's screen was scanned. A laptop that is known already is only opened, a new one is added. */
    private var invite: Found? = null
    fun invited(u: Uri) = ui {
        val host = u.getQueryParameter("h") ?: ""; val port = u.getQueryParameter("p")?.toIntOrNull() ?: 0; val id = (u.getQueryParameter("i") ?: "").take(60)
        if (!atHome(host) || port !in 1..65535 || id.isEmpty() || pairLine != null) return@ui // any page could send such a link, so only addresses at home count
        val f = Found(id, "", host, port, true); val known = laptops.firstOrNull { it.id == id }
        if (known == null) { join(f); return@ui }
        invite = f; met(f); if (laptop?.id != id) use(laptops.first { it.id == id }) else { leaveLive(); if (adding) stopAdding() }
        say("“${known.name}” is already added")
    }
    private fun join(f: Found) { tried.add(f.id); leaveLive(); trouble = null; adding = laptop != null; place = Place.Welcome; pair(f.host, f.port) }
    /** Only addresses inside a home. Never one from the internet. */
    private fun atHome(host: String): Boolean {
        val b = host.split(".").map { p -> p.toIntOrNull()?.takeIf { it in 0..255 && p.length <= 3 } ?: return false }; if (b.size != 4) return false
        return b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] in 16..31 || b[0] == 169 && b[1] == 254
    }
    /** Laptops this phone has already tried to join by itself. Someone who said no is not asked again and again. */
    private val tried = HashSet<String>()
    fun joinAlone(found: List<Found>) { val f = found.filter { it.adding && laptops.none { l -> l.id == it.id } }.singleOrNull() ?: return; if (pairLine == null && pairing == null && tried.add(f.id)) pair(f.host, f.port) }
    private fun stopPair(why: String) = main.post { pairing = null; trouble = why }
    fun sayMatch() { pairLine?.send("match"); pairing = pairing?.copy(mine = true) }
    fun cancelPair() { val l = pairLine; pairLine = null; l?.close(); pairing = null; trouble = null } // forgotten first, so saying no is not reported as a problem
    /** Switches to another laptop, or to none. */
    fun use(l: Laptop?) {
        val old = synchronized(gate) { laptop = l; line.also { line = null } }; old?.close(); Mirror.stop(); asks = null
        online = false; run = null; seats = emptyList(); hands = false; casting = false; adding = false; arrange = false; opened = ""; trouble = null
        tried.clear(); memory.current = l?.id; commands = remembered(); place = if (l == null) Place.Welcome else Place.Home
        wake()
    }
    /** A laptop answered on the network, maybe from a new address. */
    fun met(f: Found) { laptops.firstOrNull { it.id == f.id }?.let { if (it.host != f.host || it.port != f.port) store(it.copy(host = f.host, port = f.port)) } }
    fun addAnother() { trouble = null; tried.clear(); adding = true; place = Place.Welcome }
    fun stopAdding() { cancelPair(); adding = false; if (laptop != null) place = Place.Home }
    fun forget(why: String? = null) {
        val l = laptop ?: return; laptops = laptops.filter { it.id != l.id }; memory.laptops = laptops; memory.commands(l.id, null)
        use(laptops.firstOrNull()); showOn("me"); if (laptop == null) trouble = why else if (why != null) note = why.replace("the laptop", "“${l.name}”")
    }

    // ---- The phone's own way to send its screen to a TV. Works with most TVs, also without Lanora on them.
    fun castPhone() {
        val ways = buildList {
            if (android.os.Build.MANUFACTURER.equals("samsung", true)) { add(Intent(Intent.ACTION_MAIN).setClassName("com.samsung.android.smartmirroring", "com.samsung.android.smartmirroring.CastingActivity")); add(Intent("com.samsung.wfd.LAUNCH_WFD_PICKER_DLG")) }
            add(Intent(Settings.ACTION_CAST_SETTINGS)); add(Intent("android.settings.WIFI_DISPLAY_SETTINGS"))
        }
        if (ways.none { w -> runCatching { app.startActivity(w.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }.isSuccess }) say("Open it from your phone’s quick settings: Cast, Screen share or Smart View")
    }
}
