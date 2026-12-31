package app.lanora.ui

import androidx.compose.foundation.Canvas
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.PointMode
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.unit.dp
import app.lanora.Lanora
import org.json.JSONArray
import org.json.JSONObject
import kotlin.math.abs

/** One panel of the control screen. Places are parts of the whole (0 to 1), so an arrangement fits any phone. For the bar, x and y say how far along the free space it sits. */
data class Panel(val kind: String, val x: Float, val y: Float, val w: Float, val h: Float, val alpha: Float = 1f)
class Preset(val name: String, val panels: List<Panel>)

object Layouts {
    val kinds = listOf(Triple("screen", "Screen", "monitor"), Triple("pad", "Mouse pad", "pad"), Triple("keys", "Keys", "keyboard"), Triple("media", "Media", "play"), Triple("commands", "Commands", "spark"))
    const val BAR = 52f; const val GAP = 8f
    fun name(kind: String) = kinds.firstOrNull { it.first == kind }?.second ?: "Buttons"
    /** The smallest useful size, in dp. */
    fun least(kind: String) = when (kind) { "screen" -> 120f to 68f; "pad" -> 120f to 96f; "keys" -> 116f to 50f; "media" -> 116f to 50f; else -> 116f to 56f }

    fun key(wide: Boolean, remote: Boolean) = (if (wide) "land" else "port") + if (remote) "_tv" else ""
    fun load(key: String): List<Panel>? = Lanora.memory.deck(key)?.let { text ->
        runCatching {
            fun num(o: JSONObject, k: String): Float { val v = o.getDouble(k).toFloat(); require(v.isFinite()); return v.coerceIn(0f, 1f) }
            val a = JSONArray(text); val all = (0 until a.length()).map(a::getJSONObject).map { o -> Panel(o.getString("k"), num(o, "x"), num(o, "y"), num(o, "w"), num(o, "h"), num(o, "a").coerceAtLeast(.15f)) }.filter { p -> p.kind == "bar" || kinds.any { it.first == p.kind } }.distinctBy { it.kind }
            if (all.any { it.kind == "bar" }) all else all + Panel("bar", .5f, 1f, 0f, 0f)
        }.getOrNull()?.takeIf { l -> l.any { it.kind != "bar" } }
    }
    fun save(key: String, panels: List<Panel>?) = Lanora.memory.deck(key, panels?.let { l -> JSONArray(l.map { JSONObject().put("k", it.kind).put("x", it.x.toDouble()).put("y", it.y.toDouble()).put("w", it.w.toDouble()).put("h", it.h.toDouble()).put("a", it.alpha.toDouble()) }).toString() })

    /** Good arrangements to start from. The first one is used until people make their own. Sizes are in dp. */
    fun presets(w: Float, h: Float, wide: Boolean, remote: Boolean): List<Preset> {
        fun p(kind: String, l: Float, t: Float, r: Float, b: Float, alpha: Float = 1f) = Panel(kind, l / w, t / h, (r - l) / w, (b - t) / h, alpha)
        fun bar(x: Float, y: Float) = Panel("bar", x, y, 0f, 0f)
        val g = GAP; val low = h - BAR - g; val under = BAR + g
        return if (!wide) if (!remote) listOf(
            Preset("Balanced", listOf(p("screen", 0f, 0f, w, h * .36f), p("pad", 0f, h * .36f + g, w, low), bar(.5f, 1f))),
            Preset("Big pad", listOf(p("screen", 0f, 0f, w, h * .22f), p("pad", 0f, h * .22f + g, w, low), bar(.5f, 1f))),
            Preset("Everything", listOf(p("screen", 0f, 0f, w, h * .28f), p("pad", 0f, h * .28f + g, w, h * .58f), p("keys", 0f, h * .58f + g, w, h * .74f), p("media", 0f, h * .74f + g, w, h * .74f + g + 52), p("commands", 0f, h * .74f + 2 * g + 52, w, low), bar(.5f, 1f))),
            Preset("Full screen", listOf(p("screen", 0f, 0f, w, h), p("pad", w * .3f, h * .62f, w, low, .55f), bar(.5f, 1f))),
            Preset("Only the pad", listOf(p("pad", 0f, 0f, w, low), bar(.5f, 1f))),
        ) else listOf(
            Preset("Remote", listOf(p("commands", 0f, 0f, w, 128f), p("pad", 0f, 128f + g, w, low - 52 - g), p("media", 0f, low - 52, w, low), bar(.5f, 1f))),
            Preset("Only the pad", listOf(p("pad", 0f, 0f, w, low), bar(.5f, 1f))),
            Preset("Everything", listOf(p("commands", 0f, 0f, w, h * .22f), p("pad", 0f, h * .22f + g, w, h * .62f), p("keys", 0f, h * .62f + g, w, low - 52 - g), p("media", 0f, low - 52, w, low), bar(.5f, 1f))),
        ) else if (!remote) { val s = w * .69f; val m = w * .62f; listOf(
            Preset("Side by side", listOf(p("screen", 0f, 0f, s, h), p("pad", s + g, under, w, h), bar(1f, 0f))),
            Preset("Left hand", listOf(p("screen", w - s, 0f, w, h), p("pad", 0f, under, w - s - g, h), bar(0f, 0f))),
            Preset("Full screen", listOf(p("screen", 0f, 0f, w, h), p("pad", w * .64f, h * .40f, w, h, .5f), bar(1f, 0f))),
            Preset("Everything", listOf(p("screen", 0f, 0f, m, h * .68f), p("commands", 0f, h * .68f + g, m * .52f, h), p("media", m * .52f + g, h * .68f + g, m, h), p("pad", m + g, under, w, h * .68f), p("keys", m + g, h * .68f + g, w, h), bar(1f, 0f))),
            Preset("Only the pad", listOf(p("pad", 0f, under, w, h), bar(1f, 0f))),
        ) } else { val s = w * .62f; listOf(
            Preset("Remote", listOf(p("pad", 0f, 0f, s, h), p("commands", s + g, under, w, h * .66f), p("media", s + g, h * .66f + g, w, h), bar(1f, 0f))),
            Preset("Only the pad", listOf(p("pad", 0f, under, w, h), bar(1f, 0f))),
        ) }
    }
    /** What people have now: their own arrangement, or the first good one. */
    fun now(w: Float, h: Float, wide: Boolean, remote: Boolean) = load(key(wide, remote)) ?: presets(w, h, wide, remote)[0].panels

    fun rect(p: Panel, w: Float, h: Float, bar: Size): Rect = if (p.kind == "bar") Rect(Offset((w - bar.width).coerceAtLeast(0f) * p.x, (h - bar.height).coerceAtLeast(0f) * p.y), bar) else Rect(Offset(p.x * w, p.y * h), Size(p.w * w, p.h * h))
    fun back(kind: String, r: Rect, w: Float, h: Float, bar: Size, alpha: Float) = if (kind == "bar") Panel(kind, (r.left / (w - bar.width).coerceAtLeast(1f)).coerceIn(0f, 1f), (r.top / (h - bar.height).coerceAtLeast(1f)).coerceIn(0f, 1f), 0f, 0f, alpha) else Panel(kind, r.left / w, r.top / h, r.width / w, r.height / h, alpha)

    /** Edges like to line up with the screen, with the middle and with each other. */
    class Snap(val rect: Rect, val lines: List<Pair<Boolean, Float>>)
    fun snap(r: Rect, others: List<Rect>, w: Float, h: Float, gap: Float, reach: Float, moves: Boolean, left: Boolean, top: Boolean, right: Boolean, bottom: Boolean): Snap {
        val lines = ArrayList<Pair<Boolean, Float>>()
        fun near(v: Float, all: List<Float>) = all.minByOrNull { abs(it - v) }?.takeIf { abs(it - v) < reach }
        fun axis(low: Float, high: Float, size: Float, starts: List<Float>, ends: List<Float>, up: Boolean, a: Boolean, b: Boolean): Pair<Float, Float> {
            if (moves) {
                val hits = listOfNotNull(near(low, starts)?.let { it - low to it }, near(high, ends)?.let { it - high to it }, near((low + high) / 2, listOf(size / 2))?.let { it - (low + high) / 2 to it }); val best = hits.minByOrNull { abs(it.first) }
                val d = best?.first ?: 0f; if (best != null) lines += up to best.second; val span = high - low; val at = (low + d).coerceIn(0f, (size - span).coerceAtLeast(0f)); return at to at + span
            }
            var l = low; var hi = high
            if (a) near(low, starts)?.let { l = it; lines += up to it }; if (b) near(high, ends)?.let { hi = it; lines += up to it }
            return l to hi
        }
        val (l, rr) = axis(r.left, r.right, w, listOf(0f) + others.map { it.right + gap } + others.map { it.left }, listOf(w) + others.map { it.left - gap } + others.map { it.right }, true, left, right)
        val (t, b) = axis(r.top, r.bottom, h, listOf(0f) + others.map { it.bottom + gap } + others.map { it.top }, listOf(h) + others.map { it.top - gap } + others.map { it.bottom }, false, top, bottom)
        return Snap(Rect(l, t, rr, b), lines)
    }
}

/** A small drawing of an arrangement. */
@Composable fun Mini(panels: List<Panel>, modifier: Modifier = Modifier, wide: Boolean, picked: Boolean = false) {
    val light = accent; val r = room
    Canvas(modifier) {
        val inset = 4.dp.toPx(); val w = size.width - 2 * inset; val h = size.height - 2 * inset; val hair = Stroke(1.dp.toPx()); val round = CornerRadius(2.5.dp.toPx())
        drawRoundRect(if (r.dark) r.field else r.panel, cornerRadius = CornerRadius(7.dp.toPx())); drawRoundRect(if (picked) light else r.ink.copy(alpha = .22f), cornerRadius = CornerRadius(7.dp.toPx()), style = Stroke((if (picked) 1.8f else 1f).dp.toPx()))
        val bar = Size(w * if (wide) .26f else .5f, if (wide) h * .13f else h * .055f)
        for (p in panels.sortedBy { if (it.kind == "screen") 0 else 1 }) {
            val b = Layouts.rect(p, w, h, bar).translate(inset, inset); val at = b.topLeft; val s = b.size
            when (p.kind) {
                "screen" -> { drawRoundRect(light.copy(alpha = if (r.dark) .34f else .26f), at, s, round); drawRoundRect(light.copy(alpha = .75f), at, s, round, hair) }
                "pad" -> { drawRoundRect(r.raise.copy(alpha = if (p.alpha < 1f) .75f else 1f), at, s, round); drawRoundRect(r.ink.copy(alpha = .2f), at, s, round, hair); val gap = 5.dp.toPx(); val dots = ArrayList<Offset>(); var y = at.y + gap * .8f; while (y < b.bottom - gap * .4f) { var x = at.x + gap * .8f; while (x < b.right - gap * .4f) { dots += Offset(x, y); x += gap }; y += gap }; drawPoints(dots, PointMode.Points, r.ink.copy(alpha = .55f), 1.1.dp.toPx(), StrokeCap.Round) }
                "bar" -> drawRoundRect(r.ink.copy(alpha = .62f), at, s, CornerRadius(s.height / 2))
                else -> { drawRoundRect(r.ink.copy(alpha = .16f), at, s, round); drawRoundRect(r.ink.copy(alpha = .2f), at, s, round, hair) }
            }
        }
    }
}
