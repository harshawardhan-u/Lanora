package app.lanora.link

import android.view.Surface
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import app.lanora.Lanora
import org.json.JSONObject
import kotlin.concurrent.thread

/** One look at the laptop's screen: the live picture, the sound, and where the action is. */
class Watching {
    var width by mutableIntStateOf(0); var height by mutableIntStateOf(0)
    var ready by mutableStateOf(false)
    var hidden by mutableStateOf(false)
    var ended by mutableStateOf<String?>(null)
    var x by mutableFloatStateOf(.5f); var y by mutableFloatStateOf(.5f); var shape by mutableStateOf("arrow")
    var left by mutableFloatStateOf(0f); var top by mutableFloatStateOf(0f); var right by mutableFloatStateOf(1f); var bottom by mutableFloatStateOf(1f)
    /** True while the person moves the pointer with the mouse pad. The picture then follows the pointer. */
    var byHand by mutableStateOf(false)
    private var realX = .5f; private var realY = .5f; private var moved = 0L
    /** Moves the pointer on the phone right away, before the laptop answers, so it sticks to the finger. */
    fun nudge(dx: Float, dy: Float) { x = (x + dx).coerceIn(0f, 1f); y = (y + dy).coerceIn(0f, 1f); moved = System.nanoTime(); byHand = true; if (shape == "none") shape = "arrow" }
    /** Once the finger rests, the pointer glides to where the laptop says it really is. */
    fun settle(dt: Float) { if (System.nanoTime() - moved > 220_000_000L && (x != realX || y != realY)) { val far = kotlin.math.abs(x - realX) + kotlin.math.abs(y - realY); if (far < .0008f || !byHand) { x = realX; y = realY } else { val k = 1 - kotlin.math.exp(-dt * 26f); x += (realX - x) * k; y += (realY - y) * k } } }
    var tap by mutableStateOf<Triple<Float, Float, Long>?>(null)
    /** Pictures shown so far. */
    @Volatile var count = 0; private set

    @Volatile private var videoW = 0; @Volatile private var videoH = 0 // the size of the pictures that arrive now; the laptop may change it
    @Volatile private var line: Line? = null; @Volatile private var surface: Surface? = null; @Volatile private var player: Player? = null; private var speaker: Speaker? = null; @Volatile private var stop = false
    private val gate = Object(); @Volatile private var failures = 0 // how often the video chip of this phone gave up

    fun begin() = thread(name = "lanora-watch", isDaemon = true) {
        var tries = 0
        while (!stop && tries < 4) {
            val l = Lanora.laptop ?: break
            try {
                Line.open(l.host, l.port, l.pin).also { line = it }.use2 { c ->
                    c.send("hello", "id" to Lanora.memory.me, "token" to l.token, "role" to "view")
                    c.timeout(7000) // the laptop says where the pointer is every two seconds, even when nothing moves: silence means the line is dead
                    if (Lanora.memory.sound) sound(true)
                    while (!stop) { val p = c.read(); tries = 0; when (p.type) { VIDEO -> video(p.data, c); SOUND -> speaker?.play(p.data); TEXT -> news(JSONObject(String(p.data))) } }
                }
            } catch (_: Exception) { }
            closePlayer(); Lanora.main.post { ready = false }
            if (ended != null) break
            tries++; if (!stop) Thread.sleep(400L * tries)
        }
        if (!stop) Lanora.main.post { if (ended == null) ended = "The connection was lost." }
    }
    private inline fun Line.use2(block: (Line) -> Unit) { try { block(this) } finally { close() } }

    private fun news(m: JSONObject) {
        when (m.optString("t")) {
            "screen" -> { val w = m.getInt("w"); val h = m.getInt("h"); if (w != videoW || h != videoH) { closePlayer(); videoW = w; videoH = h }; Lanora.main.post { width = w; height = h; hidden = m.optBoolean("hidden") } }
            "hidden" -> Lanora.main.post { hidden = m.optBoolean("on") }
            "cursor" -> { val s = m.optString("s"); Lanora.main.post { realX = m.optDouble("x").toFloat(); realY = m.optDouble("y").toFloat(); shape = s; if (System.nanoTime() - moved > 220_000_000L && !byHand) { x = realX; y = realY } } }
            "focus" -> Lanora.main.post {
                val l = m.optDouble("x0", 0.0).toFloat(); val t = m.optDouble("y0", 0.0).toFloat(); val r = m.optDouble("x1", 1.0).toFloat(); val b = m.optDouble("y1", 1.0).toFloat()
                if (maxOf(kotlin.math.abs(l - left), kotlin.math.abs(t - top), kotlin.math.abs(r - right), kotlin.math.abs(b - bottom)) > .02f) byHand = false // another window: look at that one
                left = l; top = t; right = r; bottom = b
            }
            "tap" -> Lanora.main.post { tap = Triple(m.optDouble("x").toFloat(), m.optDouble("y").toFloat(), System.nanoTime()) }
            "bye", "no" -> { val why = m.optString("why"); Lanora.main.post { ended = why.ifEmpty { "The laptop stopped showing its screen." } } }
        }
    }
    private fun video(d: ByteArray, c: Line) {
        if (d.size < 14) return
        var time = 0L; for (i in 1..8) time = (time shl 8) or (d[i].toLong() and 255)
        val p = player ?: synchronized(gate) {
            val s = surface; if (s == null || !s.isValid || videoW == 0) return@synchronized null
            Player(s, videoW, videoH, failures % 3, { t -> count++; c.send("seen", "p" to t); if (!ready) Lanora.main.post { ready = true } }, { why -> failures++; closePlayer(); c.send("again", "why" to why) }).also { player = it }
        }
        if (p == null) { c.send("seen", "p" to time); return } // keeps the laptop from thinking this phone is slow
        p.push(d, 9, time, d[0].toInt() != 0)
    }
    private fun closePlayer() { synchronized(gate) { player?.close(); player = null } }

    fun attach(s: Surface) { synchronized(gate) { surface = s }; line?.send("again") }
    fun detach() { synchronized(gate) { surface = null }; closePlayer() }
    fun sound(on: Boolean) { synchronized(gate) { if (on && speaker == null) speaker = runCatching { Speaker() }.getOrNull() else if (!on) { speaker?.close(); speaker = null } }; line?.send("sound", "on" to on) }
    fun close() { stop = true; line?.close(); closePlayer(); synchronized(gate) { speaker?.close(); speaker = null } }
}
