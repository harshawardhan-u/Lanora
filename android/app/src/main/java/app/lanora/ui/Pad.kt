package app.lanora.ui

import android.os.SystemClock
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.ime
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.runtime.withFrameNanos
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawWithCache
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.PointMode
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextRange
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.TextFieldValue
import androidx.compose.ui.unit.dp
import app.lanora.Cmd
import app.lanora.Lanora
import app.lanora.link.Watching
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlin.math.abs
import kotlin.math.exp
import kotlin.math.hypot
import kotlin.math.roundToInt

/** A spot of light where a finger rests, or where a click just happened. */
private class Glow(var at: Offset) { var held = true; var level = 0f }
private class Ring(val at: Offset, val twice: Boolean) { var age = 0f }

/**
 * The laptop's mouse pad, on the phone. Slide to move, tap to click, two fingers to scroll or for the right button,
 * three fingers to switch windows. To drag: tap, touch again and slide, like on a laptop, or hold and slide. It never matters where on the pad the finger is.
 */
@Composable fun Pad(s: Watching, able: Boolean, buttons: Boolean, speed: Float, hint: Boolean, modifier: Modifier = Modifier, used: () -> Unit = {}) {
    val feel = LocalHapticFeedback.current; val scope = rememberCoroutineScope(); val roll = remember { arrayOfNulls<Job>(1) }; val density = LocalDensity.current.density
    val spots = remember { HashMap<Long, Glow>() }; val fading = remember { ArrayList<Glow>() }; val rings = remember { ArrayList<Ring>() }; var tick by remember { mutableIntStateOf(0) }; var alive by remember { mutableStateOf(false) }
    val may by rememberUpdatedState(able); val quick by rememberUpdatedState(speed); val touchedNow by rememberUpdatedState(used); val light = accent; val r = room
    LaunchedEffect(alive) { // the light follows the fingers and fades out softly
        var last = 0L
        while (alive) withFrameNanos { t ->
            val dt = if (last == 0L) .016f else ((t - last) / 1e9f).coerceAtMost(.05f); last = t
            spots.values.forEach { it.level += (1 - it.level) * (1 - exp(-dt * 22f)) }; fading.forEach { it.level -= dt * 2.6f }; fading.removeAll { it.level <= 0f }; rings.forEach { it.age += dt * 2.4f }; rings.removeAll { it.age >= 1f }
            if (spots.isEmpty() && fading.isEmpty() && rings.isEmpty()) alive = false
            tick++
        }
    }
    fun move(d: Offset, ms: Long) {
        val dx = d.x / density; val dy = d.y / density; val pace = hypot(dx, dy) / ms.coerceAtLeast(1)
        val gain = quick * (.9f + minOf(2.6f, pace * 1.6f)) / 1920f; val shape = if (s.height > 0) s.width / s.height.toFloat() else 1.6f // slow is exact, fast goes far
        val x = dx * gain; val y = dy * gain * shape
        if (Lanora.act("m", "a" to "move", "dx" to x.toDouble(), "dy" to y.toDouble())) s.nudge(x, y) // never pretend: without a line to the laptop the pointer stays where it is
    }
    fun click(b: String, at: Offset) { Lanora.act("m", "a" to "click", "b" to b); rings += Ring(at, b != "left"); alive = true; feel.performHapticFeedback(HapticFeedbackType.ContextClick) }
    Column(modifier.fillMaxSize()) {
        Box(Modifier.weight(1f).fillMaxWidth().semantics { contentDescription = "Mouse pad" }.pointerInput(Unit) {
            val slop = 5.dp.toPx(); val far = 42.dp.toPx(); val hold = 380L
            val soon = viewConfiguration.doubleTapTimeoutMillis; val close = 60.dp.toPx(); var tapped = 0L; var tapSpot = Offset.Zero // the last tap: a finger that comes back this soon and slides, drags
            awaitEachGesture {
                val first = awaitFirstDown(); first.consume(); if (!may) return@awaitEachGesture
                roll[0]?.cancel(); touchedNow(); alive = true; spots[first.id.value] = Glow(first.position)
                val again = first.uptimeMillis - tapped < soon && (first.position - tapSpot).getDistance() < close; tapped = 0L; var lifted = first.uptimeMillis
                fun grab(way: String) { Lanora.act("m", "a" to "down", "way" to way); feel.performHapticFeedback(HapticFeedbackType.LongPress); rings += Ring(first.position, false) }
                var most = 1; var mode = ""; var travel = Offset.Zero; var keep = Offset.Zero; var pace = Offset.Zero; var lock = ""; var mid = first.position
                while (true) {
                    val e = if (mode == "" && most == 1) withTimeoutOrNull((hold - (SystemClock.uptimeMillis() - first.uptimeMillis)).coerceAtLeast(1)) { awaitPointerEvent() } else awaitPointerEvent()
                    if (e == null) { mode = "drag"; grab(""); continue }
                    e.changes.forEach { c -> c.consume(); if (c.pressed) spots.getOrPut(c.id.value) { Glow(c.position) }.at = c.position else spots.remove(c.id.value)?.let { it.held = false; fading += it } }
                    val down = e.changes.filter { it.pressed }; if (down.isEmpty()) { lifted = e.changes.maxOf { it.uptimeMillis }; break }
                    if (down.size > most) { most = down.size; travel = Offset.Zero }
                    val both = down.filter { it.previousPressed }; if (both.isEmpty()) continue
                    val d = both.fold(Offset.Zero) { a, c -> a + (c.position - c.previousPosition) } / both.size.toFloat(); val ms = (both[0].uptimeMillis - both[0].previousUptimeMillis).coerceAtLeast(1); mid = down.fold(Offset.Zero) { a, c -> a + c.position } / down.size.toFloat()
                    travel += d
                    if (mode == "" && most == 1 && again && travel.getDistance() > slop) { mode = "drag"; grab(if (abs(travel.x) > abs(travel.y)) "x" else "y") }
                    if (mode == "drag") move(d, ms)
                    else if (most == 1) { if (mode == "" && travel.getDistance() > slop) mode = "move"; if (mode == "move") move(d, ms) }
                    else if (most == 2 && down.size == 2) {
                        if (mode != "scroll" && travel.getDistance() > slop) { mode = "scroll"; lock = if (abs(travel.y) > 1.7f * abs(travel.x)) "y" else if (abs(travel.x) > 1.7f * abs(travel.y)) "x" else "" }
                        if (mode == "scroll") { val a = Offset(if (lock == "y") 0f else d.x, if (lock == "x") 0f else d.y); keep += a; pace = pace * .6f + a / ms.toFloat() * .4f; keep = wheel(keep, density, quick) }
                    } else if (most >= 3 && mode != "swipe" && travel.getDistance() > far) {
                        mode = "swipe"; feel.performHapticFeedback(HapticFeedbackType.GestureThresholdActivate)
                        Lanora.act("key", "v" to if (abs(travel.x) > abs(travel.y)) "Alt+Tab" else if (travel.y < 0) "Win+Tab" else "Win+D")
                    }
                }
                if (mode == "drag") Lanora.act("m", "a" to "up")
                else if (mode == "") { if (most == 1) { click("left", mid); tapped = lifted; tapSpot = mid } else if (SystemClock.uptimeMillis() - first.uptimeMillis < 600) click(if (most == 2) "right" else "middle", mid) }
                else if (mode == "scroll") roll[0] = scope.launch { // keeps rolling for a moment
                    var v = pace * 1000f; var rest = Offset.Zero; var last = 0L
                    while (v.getDistance() > 70f) withFrameNanos { t -> if (last != 0L) { val dt = (t - last) / 1e9f; rest = wheel(rest + v * dt, density, quick); v *= exp(-dt * 3.6f) }; last = t }
                }
            }
        }.drawWithCache {
            // The dots people feel their way on. Near a finger they grow and take the chosen light.
            val gap = 17.dp.toPx(); val cols = (size.width / gap).toInt().coerceAtLeast(1); val rows = (size.height / gap).toInt().coerceAtLeast(1); val x0 = (size.width - (cols - 1) * gap) / 2; val y0 = (size.height - (rows - 1) * gap) / 2
            val dots = ArrayList<Offset>(cols * rows); for (j in 0 until rows) for (i in 0 until cols) dots += Offset(x0 + i * gap, y0 + j * gap)
            val reach = 116.dp.toPx(); val still = r.ink.copy(alpha = if (r.dark) .22f else .26f); val dot = 1.8.dp.toPx()
            onDrawBehind {
                tick; drawPoints(dots, PointMode.Points, still, dot, StrokeCap.Round)
                fun shine(g: Glow) {
                    val l = g.level.coerceIn(0f, 1f); if (l <= 0f) return
                    drawCircle(Brush.radialGradient(listOf(light.copy(alpha = .26f * l), Color.Transparent), g.at, reach), reach, g.at)
                    val a = ((g.at.x - reach - x0) / gap).toInt().coerceAtLeast(0); val b = ((g.at.x + reach - x0) / gap).toInt().coerceAtMost(cols - 1); val c = ((g.at.y - reach - y0) / gap).toInt().coerceAtLeast(0); val d = ((g.at.y + reach - y0) / gap).toInt().coerceAtMost(rows - 1)
                    for (j in c..d) for (i in a..b) { val p = Offset(x0 + i * gap, y0 + j * gap); val near = 1 - (p - g.at).getDistance() / reach; if (near > 0) { val k = near * (.35f + .65f * near) * l; drawCircle(lerp(light, Color.White, if (r.dark) .5f * k else 0f).copy(alpha = (k * 1.5f).coerceAtMost(1f)), dot * (.5f + 1.75f * k), p) } }
                }
                spots.values.forEach(::shine); fading.forEach(::shine)
                rings.forEach { g -> val o = 1 - g.age; drawCircle(light.copy(alpha = o * .9f), (12 + 46 * g.age).dp.toPx(), g.at, style = Stroke(2.dp.toPx())); if (g.twice) drawCircle(light.copy(alpha = o * .6f), (4 + 28 * g.age).dp.toPx(), g.at, style = Stroke(2.dp.toPx())) }
            }
        }, Alignment.Center) {
            if (!Lanora.online) Txt("Getting back to your laptop…", 15, room.soft, align = androidx.compose.ui.text.style.TextAlign.Center, modifier = Modifier.padding(24.dp).widthIn(max = 300.dp))
            else if (!able) Txt("Mouse and keys are switched off on the laptop. You can still watch and press commands.", 15, room.soft, align = androidx.compose.ui.text.style.TextAlign.Center, modifier = Modifier.padding(24.dp).widthIn(max = 300.dp))
            else if (hint) BoxWithConstraints(Modifier.fillMaxSize(), Alignment.Center) { val tall = maxHeight
                if (tall > 170.dp && maxWidth > 190.dp) Column(Modifier.graphicsLayer { alpha = if (tick < 0 || spots.isEmpty()) 1f else .25f }.clip(RoundedCornerShape(16.dp)).background(room.panel.copy(alpha = .82f)).padding(18.dp, 13.dp), Arrangement.spacedBy(5.dp)) {
                    listOf("Slide" to "move", "Tap" to "click", "Two fingers" to "scroll", "Two-finger tap" to "right click", "Tap twice, slide" to "drag").take(if (tall > 230.dp) 5 else 3).forEach { (a, b) -> Row { Txt(a, 14, room.ink, true, Modifier.widthIn(min = 112.dp)); Txt(b, 14, room.soft) } }
                }
            }
        }
        if (buttons && able) Row(Modifier.fillMaxWidth().height(50.dp).background(room.ink.copy(alpha = .03f))) {
            @Composable fun button(which: String, says: String, part: Float) { var on by remember { mutableStateOf(false) }
                Box(Modifier.weight(part).fillMaxHeight().semantics { contentDescription = says; role = Role.Button }.background(if (on) light.copy(alpha = .24f) else Color.Transparent).pointerInput(Unit) {
                    // Down while held, so holding a button and sliding on the pad drags things.
                    awaitEachGesture { awaitFirstDown().consume(); on = true; touchedNow(); feel.performHapticFeedback(HapticFeedbackType.ContextClick); Lanora.act("m", "a" to "down", "b" to which); try { while (true) { val e = awaitPointerEvent(); e.changes.forEach { it.consume() }; if (e.changes.none { it.pressed }) break } } finally { on = false; Lanora.act("m", "a" to "up", "b" to which) } }
                }, Alignment.Center) { Box(Modifier.size(26.dp, 3.dp).clip(RoundedCornerShape(2.dp)).background(if (on) light else room.ink.copy(alpha = .3f))) }
            }
            button("left", "Left button", 1.35f); Box(Modifier.padding(vertical = 12.dp).size(1.dp, 26.dp).background(room.line)); button("right", "Right button", 1f)
        }
    }
}
/** Turns finger movement into wheel movement and gives back what is too little to send. */
private fun wheel(px: Offset, density: Float, speed: Float): Offset {
    val f = 3.1f / density * speed.coerceIn(.6f, 1.6f); val dy = (px.y * f).roundToInt(); val dx = (-px.x * f).roundToInt(); if (abs(dy) < 6 && abs(dx) < 6) return px
    Lanora.act("m", "a" to "wheel", "dy" to dy, "dx" to dx); return Offset.Zero
}

// ---- Keys
/** Ctrl, Alt, Shift and Win wait for the next key, so one finger is enough for Ctrl+C. */
object Board {
    val held = mutableStateListOf<String>(); private val order = listOf("Ctrl", "Alt", "Shift", "Win")
    fun key(k: String) { if (k in order) { if (k in held) { held -= k; if (k == "Win") send("Win") } else held += k } else send(k) }
    private fun send(k: String) { val all = if (k == "Win") listOf(k) else order.filter { it in held } + k; held.clear(); Lanora.act("key", "v" to all.joinToString("+")) }
    fun type(text: String) { if (held.isNotEmpty() && text.length == 1 && text[0].code < 128 && text[0].isLetterOrDigit()) send(text.uppercase()) else { held.clear(); Lanora.act("text", "v" to text) } }
}
private val Handy = listOf("Esc" to "Esc", "Tab" to "Tab", "Ctrl" to "Ctrl", "Alt" to "Alt", "Shift" to "Shift", "Win" to "Win", "←" to "Left", "↑" to "Up", "↓" to "Down", "→" to "Right", "Enter" to "Enter", "Delete" to "Backspace", "Copy" to "Ctrl+C", "Paste" to "Ctrl+V", "Undo" to "Ctrl+Z", "All" to "Ctrl+A", "Next app" to "Alt+Tab", "Close app" to "Alt+F4", "Space" to "Space", "Page ↑" to "Page Up", "Page ↓" to "Page Down")
private val again = setOf("Left", "Right", "Up", "Down", "Backspace", "Page Up", "Page Down")

@Composable private fun KeyCap(text: String?, icon: String?, says: String, modifier: Modifier, on: Boolean = false, repeats: Boolean = false, side: androidx.compose.ui.unit.Dp = 3.dp, press: () -> Unit) {
    val feel = LocalHapticFeedback.current; var held by remember { mutableStateOf(false) }; val touch = remember { MutableInteractionSource() }; val pressed by touch.collectIsPressedAsState(); val down = held || pressed; val shape = RoundedCornerShape(11.dp); val now by rememberUpdatedState(press); val go = { feel.performHapticFeedback(HapticFeedbackType.ContextClick); now() }
    Box(modifier.semantics { contentDescription = says; role = Role.Button }.clip(shape).background(if (on) accent else if (down) accent.copy(alpha = .28f) else room.ink.copy(alpha = if (room.dark) .07f else .05f)).border(1.dp, if (down || on) accent.copy(alpha = .7f) else room.line, shape).then(if (repeats) Modifier.keyPress({ held = it }, go) else Modifier.clickable(touch, null, onClick = go)), Alignment.Center) {
        val ink = if (on) on(accent) else room.ink; if (icon != null) Ico(icon, 21.dp, ink) else Txt(text ?: "", 14, ink, true, Modifier.padding(horizontal = side), lines = 1)
    }
}
/** As many keys as fit, in even rows. */
@Composable fun KeysPanel() = BoxWithConstraints(Modifier.fillMaxSize().padding(8.dp)) {
    val cols = (maxWidth.value / 62f).toInt().coerceIn(2, 11); val rows = ((maxHeight.value + 6) / 46f).toInt().coerceAtLeast(1); val tall = ((maxHeight.value - (rows - 1) * 6) / rows).coerceIn(34f, 64f).dp
    LazyVerticalGrid(GridCells.Fixed(cols), Modifier.fillMaxSize(), horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(6.dp), userScrollEnabled = cols * rows < Handy.size) {
        items(Handy, { it.second }) { (t, k) -> KeyCap(t, null, t, Modifier.fillMaxWidth().height(tall), k in Board.held, k in again) { Board.key(k) } }
    }
}
@Composable fun MediaPanel() = BoxWithConstraints(Modifier.fillMaxSize().padding(7.dp)) {
    val all = listOf(Triple("prev", "Previous", "Previous"), Triple("play", "Play or pause", "Play"), Triple("skip", "Next", "Next"), Triple("mute", "Mute the laptop", "Volume Mute"), Triple("quieter", "Quieter", "Volume Down"), Triple("sound", "Louder", "Volume Up"))
    val rows = if (maxWidth.value / maxHeight.value.coerceAtLeast(1f) > 2.6f) 1 else if (maxWidth.value / maxHeight.value.coerceAtLeast(1f) > .7f) 2 else 3
    Column(Modifier.fillMaxSize(), Arrangement.spacedBy(6.dp)) { all.chunked(6 / rows).forEach { row -> Row(Modifier.weight(1f).fillMaxWidth(), Arrangement.spacedBy(6.dp)) { row.forEach { (i, says, k) -> KeyCap(null, i, says, Modifier.weight(1f).fillMaxHeight(), repeats = k.startsWith("Volume") && k != "Volume Mute") { Lanora.act("key", "v" to k) } } } } }
}
@Composable fun CommandsPanel(press: (Cmd) -> Unit) = Box(Modifier.fillMaxSize()) {
    if (Lanora.commands.isEmpty()) Txt("No commands yet. Record one on the laptop.", 14, room.soft, modifier = Modifier.align(Alignment.Center).padding(12.dp))
    LazyVerticalGrid(GridCells.Adaptive(124.dp), Modifier.fillMaxSize(), contentPadding = PaddingValues(8.dp), horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
        items(Lanora.commands, { it.id }) { c ->
            val busy = Lanora.run?.let { it.busy && it.command == c.id } == true; val touch = remember { MutableInteractionSource() }
            Row(Modifier.fillMaxWidth().height(50.dp).lit(colourOf(c.color), { if (busy) 1f else 0f }, room, 12.dp).then(if (busy) Modifier.runner(colourOf(c.color), 12.dp) else Modifier).clickable(touch, null, role = Role.Button) { press(c) }.padding(horizontal = 11.dp), Arrangement.spacedBy(9.dp), Alignment.CenterVertically) { Ico(c.icon, 20.dp, colourOf(c.color)); Txt(c.name, 14, bold = true, lines = 2) }
        }
    }
}
/** The phone's own keyboard types on the laptop. Above it sit the keys a phone keyboard does not have. */
@Composable fun Typing(close: () -> Unit) {
    val focus = remember { FocusRequester() }; val board = LocalSoftwareKeyboardController.current; val start = TextFieldValue("  ", TextRange(2)); var v by remember { mutableStateOf(start) }
    LaunchedEffect(Unit) { focus.requestFocus(); board?.show() }
    // Putting the keyboard away, for example with Back, also puts these keys away.
    val up = WindowInsets.ime.getBottom(LocalDensity.current) > 0; var was by remember { mutableStateOf(false) }
    LaunchedEffect(up) { if (up) was = true else if (was) { delay(120); close() } }
    Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(6.dp), Alignment.CenterVertically) {
        BasicTextField(v, { n ->
            val old = v.text; val new = n.text; val same = old.commonPrefixWith(new).length
            repeat(old.length - same) { Board.key("Backspace") }
            val add = new.substring(same); if (add.isNotEmpty()) Board.type(add)
            v = if (new.length < 2 || new.length > 400) start else n
        }, Modifier.size(1.dp).focusRequester(focus), keyboardOptions = KeyboardOptions(autoCorrectEnabled = false, imeAction = ImeAction.Send), keyboardActions = KeyboardActions { Board.key("Enter"); v = start })
        Row(Modifier.weight(1f).clip(RoundedCornerShape(11.dp)).horizontalScroll(rememberScrollState()), Arrangement.spacedBy(6.dp)) { Handy.filter { it.second != "Space" }.forEach { (t, k) -> KeyCap(t, null, t, Modifier.height(42.dp).widthIn(min = 46.dp), k in Board.held, side = 13.dp) { Board.key(k) } } }
        Pill(null, "down", { board?.hide(); close() }, back = accent, says = "Hide keyboard", tall = 42.dp)
    }
}
