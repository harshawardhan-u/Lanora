package app.lanora.ui

import android.graphics.SurfaceTexture
import android.view.Surface
import android.view.TextureView
import androidx.activity.compose.BackHandler
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.animateRectAsState
import androidx.compose.animation.core.snap
import androidx.compose.animation.core.spring
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.requiredSize
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.systemBars
import androidx.compose.foundation.layout.displayCutout
import androidx.compose.foundation.layout.union
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.wrapContentSize
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.runtime.withFrameNanos
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.TransformOrigin
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.translate
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import androidx.compose.ui.util.lerp
import androidx.compose.ui.viewinterop.AndroidView
import app.lanora.Cmd
import app.lanora.Run
import app.lanora.Lanora
import app.lanora.link.Radio
import app.lanora.link.Watching
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlin.math.exp
import kotlin.math.hypot
import kotlin.math.roundToInt

/** Decides which part of the laptop fills the picture. On its own it follows the action, so words are big enough to read. */
class Camera {
    var zoom by mutableFloatStateOf(0f); var cx by mutableFloatStateOf(.5f); var cy by mutableFloatStateOf(.5f); var follow by mutableStateOf(true)
    var view by mutableStateOf(IntSize.Zero); var w = 0; var h = 0
    fun fit() = if (w == 0) 1f else minOf(view.width / w.toFloat(), view.height / h.toFloat())
    fun fill() = if (w == 0) 1f else maxOf(view.width / w.toFloat(), view.height / h.toFloat())
    fun left(z: Float = zoom, x: Float = cx) = place(view.width, w * z, x); fun top(z: Float = zoom, y: Float = cy) = place(view.height, h * z, y)
    private fun place(view: Int, all: Float, at: Float) = if (all <= view) (view - all) / 2 else (view / 2 - at * all).coerceIn(view - all, 0f)
    fun settle() { if (w * zoom > view.width) cx = (view.width / 2 - left()) / (w * zoom) else cx = .5f; if (h * zoom > view.height) cy = (view.height / 2 - top()) / (h * zoom) else cy = .5f }
    fun all() { follow = false; zoom = fit(); cx = .5f; cy = .5f }

    /** Glides towards what matters: the pointer while a hand is on the mouse pad, otherwise the window in front. */
    fun step(dt: Float, s: Watching, tv: Boolean) {
        if (w == 0 || view.width == 0) return
        val fit = fit(); if (zoom == 0f) zoom = fit
        if (tv) { zoom = fit; cx = .5f; cy = .5f; return }
        if (zoom < fit) zoom = fit
        if (!follow && !s.byHand) return
        val ww = (s.right - s.left).coerceIn(.05f, 1f); val hh = (s.bottom - s.top).coerceIn(.05f, 1f); val across = view.width / (w * minOf(ww * 1.04f, if (view.height > view.width) .52f else 1f))
        // A very low strip, such as above a sideways keyboard, shows the full width of the window and only a few lines of it.
        val goal = if (!follow) zoom else (if (view.width > view.height * 2.8f) across else minOf(across, view.height / (h * minOf(hh * 1.04f, 1f)))).coerceIn(fit, fill())
        // Keeps the pointer in view and only moves when it nears the edge, so the picture stays calm.
        fun aim(at: Float, half: Float, low: Float, high: Float, p: Float): Float { if (high - low <= half * 2) return (low + high) / 2; val calm = half * .45f; return (if (p > at + calm) p - calm else if (p < at - calm) p + calm else at).coerceIn(minOf(low + half, high - half), maxOf(low + half, high - half)) }
        val hand = s.byHand; val gx = aim(cx, view.width / (w * goal) / 2, if (hand) 0f else s.left, if (hand) 1f else s.right, s.x); val gy = aim(cy, view.height / (h * goal) / 2, if (hand) 0f else s.top, if (hand) 1f else s.bottom, s.y)
        val k = 1 - exp(-dt * if (hand) 9f else 5.5f); zoom = lerp(zoom, goal, k); cx += (gx - cx) * k; cy += (gy - cy) * k
    }
}

/** The laptop's live picture inside its panel. Fingers here only look around; the mouse pad does the clicking. */
@Composable fun Picture(s: Watching, cam: Camera, tapped: () -> Unit, again: () -> Unit) {
    val density = LocalDensity.current.density; val cmd = Origin.cmd
    Box(Modifier.fillMaxSize().background(if (room.dark) Color(0xFF07080B) else Color(0xFF10131A)).onSizeChanged { cam.view = it; if (cam.zoom > 0f && !cam.follow) cam.settle() }) {
        if (s.width > 0 && cam.view.width > 0) {
            val fit = minOf(cam.view.width / s.width.toFloat(), cam.view.height / s.height.toFloat())
            AndroidView({ c -> TextureView(c).apply { isOpaque = true; surfaceTextureListener = object : TextureView.SurfaceTextureListener {
                var made: Surface? = null
                override fun onSurfaceTextureAvailable(t: SurfaceTexture, w: Int, h: Int) { t.setDefaultBufferSize(s.width, s.height); made = Surface(t).also(s::attach) }
                override fun onSurfaceTextureSizeChanged(t: SurfaceTexture, w: Int, h: Int) { t.setDefaultBufferSize(s.width, s.height) }
                override fun onSurfaceTextureDestroyed(t: SurfaceTexture): Boolean { s.detach(); made?.release(); return true }
                override fun onSurfaceTextureUpdated(t: SurfaceTexture) { }
            } } }, Modifier.align(Alignment.TopStart).graphicsLayer { transformOrigin = TransformOrigin(0f, 0f); val z = (if (cam.zoom > 0f) cam.zoom else fit) / fit; scaleX = z; scaleY = z; translationX = cam.left(fit * z); translationY = cam.top(fit * z) }.requiredSize((s.width * fit / density).dp, (s.height * fit / density).dp))
        }
        Pointer(s, cam)
        if (!Lanora.tv) LookAround(cam, tapped)
        val paper = Color(0xFFF0F2F7); val gray = Color(0xFF99A1B3)
        @Composable fun cover(icon: String, tint: Color, title: String, text: String?, more: @Composable () -> Unit = {}) = Column(Modifier.fillMaxSize().background(Color(0xF20C0E13)).padding(20.dp), Arrangement.spacedBy(6.dp, Alignment.CenterVertically), Alignment.CenterHorizontally) { Ico(icon, 34.dp, tint, 1.6f, Modifier.padding(bottom = 4.dp)); Txt(title, 18, paper, true, align = TextAlign.Center); if (text != null) Txt(text, 14, gray, align = TextAlign.Center); more() }
        val wait by animateFloatAsState(if (s.ready) 0f else 1f, tween(260), label = "wait")
        var long by remember(s) { mutableStateOf(false) }; LaunchedEffect(s, s.ready) { long = false; if (!s.ready) { delay(8000); long = true } }
        if (wait > 0f) Box(Modifier.fillMaxSize().graphicsLayer { alpha = wait }) { cover(cmd?.icon ?: "monitor", cmd?.let { colourOf(it.color) } ?: accent, cmd?.name ?: Lanora.laptop?.name ?: "", if (long) "This takes longer than usual" else "Opening the picture…") { if (long && !Lanora.tv) Pill("Try again", null, again, Modifier.padding(top = 8.dp), paper, tall = 42.dp) } }
        if (s.hidden) cover("lock", paper, "The laptop is locked", "Or Windows is asking its owner something. The picture comes back by itself.")
        s.ended?.let { cover("monitor", gray, it, null) { if (!Lanora.tv) Pill("Show it again", null, again, Modifier.padding(top = 8.dp), paper, tall = 42.dp) } }
    }
}

/** The laptop's pointer, drawn on the phone so it glides, and a ring where it clicks. */
@Composable private fun Pointer(s: Watching, cam: Camera) {
    val ring = remember { Animatable(1f) }; var at by remember { mutableStateOf(Offset.Zero) }; val light = lightOf(Lanora.light)
    LaunchedEffect(s.tap) { s.tap?.let { at = Offset(it.first, it.second); ring.snapTo(0f); ring.animateTo(1f, tween(620)) } }
    Canvas(Modifier.fillMaxSize()) {
        if (cam.w == 0 || cam.zoom == 0f || !s.ready) return@Canvas
        val z = cam.zoom; val l = cam.left(); val t = cam.top(); val r = ring.value
        if (r < 1f) { val c = Offset(l + at.x * cam.w * z, t + at.y * cam.h * z); drawCircle(light.copy(alpha = .35f * (1 - r)), (10 + 34 * r).dp.toPx(), c); drawCircle(light.copy(alpha = 1 - r), (10 + 34 * r).dp.toPx(), c, style = Stroke(3.dp.toPx())) }
        if (s.shape == "none") return@Canvas
        val x = l + s.x * cam.w * z; val y = t + s.y * cam.h * z; val u = (if (Lanora.tv) 1.5f else 1f) * density
        translate(x, y) {
            if (s.shape == "text") { drawLine(Color.Black, Offset(0f, -9 * u), Offset(0f, 9 * u), 4 * u); drawLine(Color.White, Offset(0f, -8 * u), Offset(0f, 8 * u), 2 * u) }
            else { val p = Path().apply { moveTo(0f, 0f); lineTo(0f, 17 * u); lineTo(4.2f * u, 13.2f * u); lineTo(7 * u, 19.4f * u); lineTo(9.8f * u, 18.2f * u); lineTo(7.1f * u, 12.2f * u); lineTo(12.6f * u, 12 * u); close() }; drawPath(p, Color.White); drawPath(p, Color(0xFF12151D), style = Stroke(1.5f * u, join = StrokeJoin.Round)) }
        }
    }
}

/** Two fingers zoom, one finger moves the picture, two quick taps go back to following the action. */
@Composable private fun LookAround(cam: Camera, tapped: () -> Unit) {
    val now by rememberUpdatedState(tapped)
    Box(Modifier.fillMaxSize().semantics { contentDescription = "Laptop screen" }.pointerInput(Unit) {
        val slop = viewConfiguration.touchSlop; var last = 0L
        awaitEachGesture {
            val first = awaitFirstDown(); var span = 0f; var mid = Offset.Zero; var moved = false; var before = first.position
            while (true) {
                val e = awaitPointerEvent(); val down = e.changes.filter { it.pressed }; if (down.isEmpty()) break
                if (down.size >= 2) {
                    val a = down[0].position; val b = down[1].position; val m = (a + b) / 2f; val d = hypot(a.x - b.x, a.y - b.y); moved = true
                    if (span == 0f) { cam.follow = false; cam.settle() } else if (cam.w > 0) {
                        val q = Offset((mid.x - cam.left()) / (cam.w * cam.zoom), (mid.y - cam.top()) / (cam.h * cam.zoom)); cam.zoom = (cam.zoom * d / span).coerceIn(cam.fit(), cam.fit() * 9f)
                        cam.cx = q.x + (cam.view.width / 2f - m.x) / (cam.w * cam.zoom); cam.cy = q.y + (cam.view.height / 2f - m.y) / (cam.h * cam.zoom); cam.settle()
                    }
                    span = d; mid = m; before = down[0].position
                } else {
                    val p = down[0].position; if (span > 0f) { span = 0f; before = p } // a finger was lifted: carry on without a jump
                    if (!moved && (p - first.position).getDistance() > slop) { moved = true; cam.follow = false; cam.settle() }
                    if (moved && cam.w > 0) { cam.cx -= (p.x - before.x) / (cam.w * cam.zoom); cam.cy -= (p.y - before.y) / (cam.h * cam.zoom); cam.settle() }
                    before = p
                }
                e.changes.forEach { it.consume() }
            }
            if (!moved) { val t = System.currentTimeMillis(); if (t - last < 320) { last = 0; if (cam.follow) cam.all() else cam.follow = true } else { last = t; now() } }
        }
    })
}

/** What the laptop is doing right now, its questions, and Stop. */
@Composable fun RunCard(r: Run, modifier: Modifier = Modifier, pad: Boolean = false) {
    val c = Lanora.commands.firstOrNull { it.id == r.command }; val hue = c?.let { colourOf(it.color) } ?: accent
    Column(modifier.glass(18.dp, room.panel.copy(alpha = .97f)).then(if (r.state == "running") Modifier.runner(hue, 18.dp) else Modifier).solid().padding(16.dp, 13.dp, 12.dp, 13.dp), Arrangement.spacedBy(11.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Ico(if (r.state == "done") "check" else if (r.state == "failed") "x" else c?.icon ?: "spark", 22.dp, if (r.state == "done") Good else if (r.state == "failed") Red else hue)
            Column(Modifier.weight(1f).padding(horizontal = 13.dp)) { Txt(r.name.ifEmpty { "Command" }, 13, room.soft, lines = 1); Txt(when (r.state) { "done" -> "Done"; "asking" -> r.why; "running" -> r.doing; else -> r.why.ifEmpty { "Stopped" } }, 16, bold = true, lines = 3) }
            if (r.state == "running") Pill("Stop", null, { Lanora.stopRun() }, Modifier.ready(), back = Red, tall = 40.dp)
        }
        if (r.state == "asking") { if (pad && r.ask == "stuck") Txt("You can do this step yourself with the mouse pad, then press “Carry on”.", 14, room.soft); AskButtons(r) }
        else if (r.total in 2..40) Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(3.dp)) { repeat(r.total) { i -> val full = i < r.step - 1 || r.state == "done"; Box(Modifier.weight(1f).size(3.dp).clip(RoundedCornerShape(2.dp)).background(if (full) hue else if (i == r.step - 1) hue.copy(alpha = .55f) else room.ink.copy(alpha = .14f))) } }
    }
}
@Composable fun AskButtons(r: Run) {
    var secret by remember(r.question) { mutableStateOf("") }; fun send() { if (secret.isNotEmpty()) { Lanora.answer(text = secret); secret = "" } }
    when (r.ask) {
        "password" -> Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) { Pill(null, "x", { Lanora.stopRun() }, says = "Stop", tall = 54.dp); Field(secret, { secret = it }, "Password", Modifier.weight(1f), secret = true, action = androidx.compose.ui.text.input.ImeAction.Send, done = ::send) { Main(null, "next", ::send, says = "Send", tall = 42.dp) } }
        "confirm" -> Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) { Pill("No, stop", null, { Lanora.answer("no") }, Modifier.ready()); Main("Yes, do it", "check", { Lanora.answer("yes") }, Modifier.weight(1f)) }
        else -> Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) { Pill("Stop", null, { Lanora.stopRun() }); Pill("Again", null, { Lanora.answer("again") }, Modifier.ready()); Main("Carry on", null, { Lanora.answer("skip") }, Modifier.weight(1f)) }
    }
}

@Composable private fun watching(yes: Boolean, turn: Int): Watching {
    val s = remember(turn, yes) { Watching() }
    DisposableEffect(s) { if (yes) s.begin(); onDispose { s.close() } }
    return s
}
@Composable private fun Moving(s: Watching, cam: Camera) = LaunchedEffect(s) { var last = 0L; while (isActive) withFrameNanos { t -> if (last != 0L) { val dt = ((t - last) / 1e9f).coerceAtMost(.05f); cam.w = s.width; cam.h = s.height; s.settle(dt); cam.step(dt, s, Lanora.tv) }; last = t } }

/** On a TV: just the picture, as large as it gets, and what is happening. */
@Composable fun TvPicture() {
    val view = LocalView.current; val s = watching(true, 0); val cam = remember { Camera() }; val run = Lanora.run; Moving(s, cam); BackHandler { Lanora.leaveLive() }
    DisposableEffect(Unit) { view.keepScreenOn = true; Radio.awake(true); onDispose { view.keepScreenOn = false; Radio.awake(false) } }
    Box(Modifier.fillMaxSize()) {
        Picture(s, cam, {}, {})
        if (s.ended != null) Main("Back", "back", { Lanora.leaveLive() }, Modifier.align(Alignment.BottomCenter).padding(48.dp).ready())
        else if (run != null) RunCard(run, Modifier.align(Alignment.BottomCenter).padding(40.dp).widthIn(max = 560.dp))
    }
}

/**
 * The control screen. Everything on it is a panel: the laptop's screen, the mouse pad, keys, media and commands.
 * People put each one where they like it, as big as they like, once for upright and once for sideways.
 */
@Composable fun Deck() {
    val view = LocalView.current; val px = LocalDensity.current.density; val feel = LocalHapticFeedback.current; val run = Lanora.run; val remote = Lanora.screen != "me"
    val wide = LocalConfiguration.current.let { it.screenWidthDp > it.screenHeightDp }; val which = Layouts.key(wide, remote); val able = Lanora.control || run?.state == "asking"
    var full by remember(wide) { mutableStateOf(IntSize.Zero) }; var area by remember(wide) { mutableStateOf(IntSize.Zero) } // without and with the phone's keyboard
    val fromCommand = remember { Lanora.opened.isNotEmpty() }; var version by remember { mutableIntStateOf(0) }
    val ready = full.width > 0 && (full.width > full.height) == wide
    var panels by remember(which, ready, version) { mutableStateOf(if (!ready) emptyList() else { val w = full.width / px; val h = full.height / px; val mine = Layouts.now(w, h, wide, remote)
        // A command should be seen. If the own arrangement has no picture, borrow one that does, just this once.
        if (fromCommand && !remote && mine.none { it.kind == "screen" }) Layouts.presets(w, h, wide, false)[0].panels else mine }) }
    var arranging by remember { mutableStateOf(Lanora.arrange) }; var chosen by remember { mutableStateOf("pad") }; var dragging by remember { mutableStateOf(false) }; var lines by remember { mutableStateOf(listOf<Pair<Boolean, Float>>()) }
    var typing by remember { mutableStateOf(false) }; var sound by remember { mutableStateOf(Lanora.memory.sound) }; var speed by remember { mutableFloatStateOf(Lanora.memory.speed) }; var buttons by remember { mutableStateOf(Lanora.memory.buttons) }
    var hint by remember { mutableStateOf(Lanora.memory.known < 3) }; var turn by remember { mutableIntStateOf(0) }; var stream by remember { mutableStateOf<Cmd?>(null) }; var told by remember { mutableStateOf(false) }; var calm by remember { mutableStateOf(false) }; var stir by remember { mutableIntStateOf(0) }
    val seen = panels.any { it.kind == "screen" }; val s = watching(seen && ready, turn); val cam = remember { Camera() }; Moving(s, cam)
    val open = remember { Animatable(0f) }; val from = remember { Origin.rect }
    DisposableEffect(Unit) { view.keepScreenOn = true; Radio.awake(true); if (Lanora.memory.known < 9) Lanora.memory.known++; onDispose { view.keepScreenOn = false; Radio.awake(false); Board.held.clear() } }
    LaunchedEffect(Unit) { open.animateTo(1f, spring(.9f, 330f)) }
    LaunchedEffect(run?.id, run?.state) { if (run?.state == "running") { s.byHand = false; typing = false } }
    val whole = !arranging && panels.any { it.kind == "screen" && it.w > .97f && it.h > .97f } // the picture fills the phone: buttons turn faint after a while, but always work
    LaunchedEffect(whole, stir) { calm = false; if (whole) { delay(3800); calm = true } }
    fun keep(l: List<Panel>) { panels = l; Layouts.save(which, l) }
    fun leave() { if (run?.busy == true && !remote) Lanora.stopRun(); Lanora.leaveLive() }
    fun press(c: Cmd) { if (Lanora.streamOf(c) != null) stream = c else { Origin.cmd = c; Lanora.press(c) } }
    BackHandler { if (stream != null) stream = null else if (arranging) arranging = false else if (typing) typing = false else leave() }

    Box(Modifier.fillMaxSize().graphicsLayer {
        val p = open.value; if (p < 1f) { alpha = (p * 1.6f).coerceIn(0f, 1f); if (from != null) { transformOrigin = TransformOrigin((from.center.x / size.width).coerceIn(0f, 1f), (from.center.y / size.height).coerceIn(0f, 1f)) }; scaleX = .9f + .1f * p; scaleY = scaleX }
    }.backdrop()) {
        val side = if (wide) 6.dp else 8.dp
        Box(Modifier.fillMaxSize().windowInsetsPadding(WindowInsets.systemBars.union(WindowInsets.displayCutout)).padding(side).onSizeChanged { full = it })
        Column(Modifier.fillMaxSize().windowInsetsPadding(WindowInsets.safeDrawing).padding(side), Arrangement.spacedBy(8.dp)) {
            Box(Modifier.weight(1f).fillMaxWidth().onSizeChanged { area = it }) {
                if (ready && area.width > 0) {
                    val w = area.width.toFloat(); val h = area.height.toFloat(); val keys = 3 + (if (seen) 2 else 0) + (if (remote) 1 else 0); val bar = Size((keys * 46 + 6) * px, Layouts.BAR * px)
                    // With the phone's keyboard open there is little room left: only the picture and the mouse pad stay, sideways just one of them.
                    val few = if (!typing) null else panels.filter { it.kind == "screen" || !(wide && seen) && it.kind == "pad" }.ifEmpty { panels.filter { it.kind != "bar" }.take(1) }
                    val box = few?.map { Rect(Offset(it.x, it.y), Size(it.w, it.h)) }?.let { l -> Rect(l.minOf { it.left }, l.minOf { it.top }, l.maxOf { it.right }, l.maxOf { it.bottom }) }
                    val shown = (few ?: panels).sortedBy { if (it.kind == "screen") 0 else if (it.kind == "bar") 2 else 1 }
                    for (p in shown) key(p.kind) {
                        val goal = if (box != null) Rect((p.x - box.left) / box.width * w, (p.y - box.top) / box.height * h, (p.x + p.w - box.left) / box.width * w, (p.y + p.h - box.top) / box.height * h) else Layouts.rect(p, w, h, bar).let { if (whole && p.kind == "screen") it.inflate(side.value * px) else it }; val r by animateRectAsState(goal, if (arranging && !dragging) spring(.85f, 500f) else snap(), label = "place"); val edge = whole && p.kind == "screen"
                        Box(Modifier.offset { IntOffset(r.left.roundToInt(), r.top.roundToInt()) }.wrapContentSize(Alignment.TopStart, unbounded = true).size((r.width / px).dp, (r.height / px).dp)) { // the full picture is a little larger than its place
                            val fade by animateFloatAsState(if (p.kind == "bar" && calm && run?.busy != true) .3f else 1f, tween(if (calm) 500 else 140), label = "fade")
                            val pane = Modifier.fillMaxSize().graphicsLayer { alpha = if (p.kind == "screen") 1f else p.alpha * fade }
                            if (p.kind == "bar") { Bar(pane, seen, remote, typing, sound, cam, { leave() }, { stir++; if (able) typing = !typing else Lanora.say("Mouse and keys are switched off on the laptop") }, { stir++; sound = !sound; Lanora.memory.sound = sound; s.sound(sound) }, { stir++; if (cam.follow) cam.all() else cam.follow = true; s.byHand = false }, { typing = false; chosen = if (seen) "screen" else "pad"; arranging = true }) }
                            else Box(pane.then(if (p.kind == "screen") Modifier.clip(RoundedCornerShape(if (edge) 0.dp else 18.dp)).then(if (edge) Modifier else Modifier.border(1.dp, room.line, RoundedCornerShape(18.dp))) else Modifier.glass(18.dp, room.panel.copy(alpha = if (p.alpha < 1f) 1f else .82f)))) { when (p.kind) {
                                "screen" -> Picture(s, cam, { stir++; if (!whole && !told && able && panels.any { it.kind == "pad" }) { told = true; Lanora.say("The mouse pad moves the pointer. Pinch here to zoom.") } }) { turn++ }
                                "pad" -> Pad(s, able, buttons, speed, hint && !arranging, used = { if (hint && Lanora.memory.known >= 3) hint = false; if (whole && !calm) { calm = true } })
                                "keys" -> KeysPanel(); "media" -> MediaPanel(); "commands" -> CommandsPanel(::press)
                            } }
                            if (arranging) Handles(p.kind, chosen == p.kind, dragging, { chosen = p.kind; if (p.kind != "screen" && p.kind != "bar") panels = panels.filter { it.kind != p.kind } + p },
                                begin = { dragging = true; Layouts.rect(panels.first { it.kind == p.kind }, w, h, bar) },
                                change = { start, d, l, t, rr, b -> val moves = !(l || t || rr || b); val (lw, lh) = Layouts.least(p.kind).let { it.first * px to it.second * px }
                                    val raw = if (moves) start.translate(d) else Rect(if (l) (start.left + d.x).coerceIn(0f, start.right - lw) else start.left, if (t) (start.top + d.y).coerceIn(0f, start.bottom - lh) else start.top, if (rr) (start.right + d.x).coerceIn(start.left + lw, w) else start.right, if (b) (start.bottom + d.y).coerceIn(start.top + lh, h) else start.bottom)
                                    val fit = Layouts.snap(raw, panels.filter { it.kind != p.kind && it.kind != "screen" || it.kind == "screen" && p.kind != "screen" && !(it.w > .97f && it.h > .97f) }.map { Layouts.rect(it, w, h, bar) }, w, h, Layouts.GAP * px, 9 * px, moves, l, t, rr, b)
                                    if (fit.lines.any { it !in lines }) feel.performHapticFeedback(HapticFeedbackType.SegmentTick); lines = fit.lines
                                    val old = panels.first { it.kind == p.kind }; val best = if (moves || fit.rect.width >= lw - 1 && fit.rect.height >= lh - 1) fit.rect else raw; panels = panels.map { if (it.kind == p.kind) Layouts.back(p.kind, best, w, h, bar, old.alpha) else it } },
                                end = { dragging = false; lines = emptyList(); Layouts.save(which, panels) })
                        }
                    }
                    if (dragging) { val light = accent; Canvas(Modifier.fillMaxSize()) { val dash = PathEffect.dashPathEffect(floatArrayOf(6.dp.toPx(), 5.dp.toPx())); lines.forEach { (up, at) -> if (up) drawLine(light, Offset(at, 0f), Offset(at, size.height), 1.4.dp.toPx(), pathEffect = dash) else drawLine(light, Offset(0f, at), Offset(size.width, at), 1.4.dp.toPx(), pathEffect = dash) } } }
                    // What the laptop is doing sits at the foot of the mouse pad, where the thumb already is.
                    if (run != null && !arranging) { val pad = shown.firstOrNull { it.kind == "pad" }?.let { Layouts.rect(it, w, h, bar) }?.takeIf { it.width > 290 * px && it.height > 150 * px } ?: Rect(0f, 0f, w, if (panels.any { it.kind == "bar" && it.y > .85f } && !typing) h - bar.height - 8 * px else h)
                        Box(Modifier.offset { IntOffset(pad.left.roundToInt(), pad.top.roundToInt()) }.size((pad.width / px).dp, (pad.height / px).dp), Alignment.BottomCenter) { RunCard(run, Modifier.padding(10.dp).widthIn(max = 460.dp).fillMaxWidth(), able && panels.any { it.kind == "pad" }) } }
                    if (arranging) { val it = panels.firstOrNull { it.kind == chosen }; val c = it?.let { Layouts.rect(it, w, h, bar).center } ?: Offset.Zero; val away by animateFloatAsState(if (dragging) .0f else 1f, tween(if (dragging) 90 else 240), label = "away")
                        val spot = if (wide) if (c.x > w / 2) Alignment.CenterStart else Alignment.CenterEnd else if (c.y > h / 2) Alignment.TopCenter else Alignment.BottomCenter
                        if (away > .02f) ArrangeCard(Modifier.align(spot).graphicsLayer { alpha = away }.padding(8.dp).widthIn(max = if (wide) 400.dp else 460.dp), wide, spot == Alignment.BottomCenter, remote, Layouts.presets(full.width / px, full.height / px, wide, remote), panels, it, speed, buttons, { l -> keep(l); if (l.none { it.kind == chosen }) chosen = l.first { it.kind != "bar" }.kind }, { chosen = it }, { v -> speed = v; Lanora.memory.speed = v }, { buttons = it; Lanora.memory.buttons = it }) { arranging = false } }
                }
            }
            if (typing) Typing { typing = false }
        }
        stream?.let { c -> StreamSheet(c) { stream = null } }
    }
}

@Composable private fun Bar(modifier: Modifier, seen: Boolean, remote: Boolean, typing: Boolean, sound: Boolean, cam: Camera, leave: () -> Unit, type: () -> Unit, hear: () -> Unit, look: () -> Unit, arrange: () -> Unit) {
    val busy = Lanora.run?.busy == true && !remote
    Row(modifier.glass(17.dp, room.raise.copy(alpha = .96f)).solid().padding(3.dp), verticalAlignment = Alignment.CenterVertically) {
        @Composable fun one(icon: String, says: String, on: Boolean = false, press: () -> Unit) = Pill(null, icon, press, back = if (on) accent.copy(alpha = .18f) else Color.Transparent, ink = if (on) accent else room.ink, says = says, tall = 46.dp)
        one(if (busy) "x" else "back", if (busy) "Stop and go back" else "Back", press = leave)
        one("keyboard", "Keyboard", typing, type)
        if (seen) { one(if (sound) "sound" else "mute", if (sound) "Sound is on" else "Sound is off", sound, hear); one("zoom", if (cam.follow) "Following the action. Press to see everything" else "Follow the action", cam.follow, look) }
        if (remote) one("tv", "Take it off the TV") { Lanora.tvOff() }
        one("arrange", "Move and resize", press = arrange)
    }
}

/** While arranging, every panel can be dragged by its middle and resized by its corners. */
@Composable private fun Handles(kind: String, picked: Boolean, dragging: Boolean, pick: () -> Unit, begin: () -> Rect, change: (Rect, Offset, Boolean, Boolean, Boolean, Boolean) -> Unit, end: () -> Unit) {
    val pickNow by rememberUpdatedState(pick); val beginNow by rememberUpdatedState(begin); val changeNow by rememberUpdatedState(change); val endNow by rememberUpdatedState(end); val light = accent; val r = room
    val info = Layouts.kinds.firstOrNull { it.first == kind }; val glow by animateFloatAsState(if (picked) 1f else 0f, tween(160), label = "picked")
    Box(Modifier.fillMaxSize().semantics { contentDescription = "Move " + Layouts.name(kind); selected = picked }.pointerInput(kind) {
        awaitEachGesture {
            val first = awaitFirstDown(); first.consume(); pickNow(); val zx = minOf(40.dp.toPx(), size.width / 3f); val zy = minOf(40.dp.toPx(), size.height / 2.2f); val at = first.position; var going = false
            var l = at.x < zx; var rr = at.x > size.width - zx; var t = at.y < zy; var b = at.y > size.height - zy; if (kind == "bar" || !((l || rr) && (t || b))) { l = false; rr = false; t = false; b = false }
            var d = Offset.Zero; var start = Rect.Zero
            while (true) { val e = awaitPointerEvent(); val c = e.changes.firstOrNull { it.id == first.id } ?: break; e.changes.forEach { it.consume() }; if (!c.pressed) break; d += c.position - c.previousPosition; if (!going && d.getDistance() > 4.dp.toPx()) { going = true; start = beginNow() }; if (going) changeNow(start, d, l, t, rr, b) }
            if (going) endNow()
        }
    }, Alignment.Center) {
        Canvas(Modifier.fillMaxSize()) {
            val e = 1.dp.toPx(); val c = androidx.compose.ui.geometry.CornerRadius(18.dp.toPx()); drawRoundRect(r.low.copy(alpha = if (dragging && picked) .25f else .5f), cornerRadius = c)
            drawRoundRect(if (picked) light else r.ink.copy(alpha = .32f), Offset(e, e), Size(size.width - 2 * e, size.height - 2 * e), c, Stroke((1f + glow).dp.toPx()))
            if (kind != "bar") { val n = minOf(18.dp.toPx(), size.height * .3f); val o = 8.dp.toPx(); val w = 3.dp.toPx(); val ink = if (picked) light else r.ink.copy(alpha = .7f)
                for ((x, sx) in listOf(o to 1f, size.width - o to -1f)) for ((y, sy) in listOf(o to 1f, size.height - o to -1f)) { val p = Path().apply { moveTo(x, y + sy * n); lineTo(x, y + sy * n * .35f); quadraticTo(x, y, x + sx * n * .35f, y); lineTo(x + sx * n, y) }; drawPath(p, ink, style = Stroke(w, cap = StrokeCap.Round, join = StrokeJoin.Round)) } }
        }
        if (info != null) Row(Modifier.glass(11.dp, r.raise, if (picked) light.copy(alpha = .6f) else r.line).padding(12.dp, 7.dp), Arrangement.spacedBy(8.dp), Alignment.CenterVertically) { Ico(info.third, 17.dp, if (picked) light else r.ink); Txt(info.second, 14, bold = true, lines = 1) }
    }
}

@Composable private fun ArrangeCard(modifier: Modifier, wide: Boolean, low: Boolean, remote: Boolean, presets: List<Preset>, panels: List<Panel>, one: Panel?, speed: Float, buttons: Boolean, keep: (List<Panel>) -> Unit, choose: (String) -> Unit, faster: (Float) -> Unit, twoButtons: (Boolean) -> Unit, done: () -> Unit) {
    var folded by remember { mutableStateOf(false) }
    Column(modifier.clip(RoundedCornerShape(20.dp)).background(room.panel.copy(alpha = .97f)).border(1.dp, room.line, RoundedCornerShape(20.dp)).solid().verticalScroll(rememberScrollState()).padding(14.dp), Arrangement.spacedBy(11.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) { Column(Modifier.weight(1f).padding(start = 3.dp)) { Txt("Make it yours", 17, wide = true); Txt("Drag to move. Pull a corner to resize.", 13, room.soft, lines = 1) }; Pill(null, if (folded == low) "up" else "down", { folded = !folded }, Modifier.padding(end = 6.dp), Color.Transparent, says = if (folded) "Show the choices" else "Fold the choices away", tall = 40.dp); Main("Done", null, done, tall = 40.dp) }
        if (folded) return@Column
        Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()), Arrangement.spacedBy(10.dp)) {
            presets.forEach { p -> val same = p.panels.size == panels.size && p.panels.all { a -> panels.any { b -> a.kind == b.kind && kotlin.math.abs(a.x - b.x) + kotlin.math.abs(a.y - b.y) + kotlin.math.abs(a.w - b.w) + kotlin.math.abs(a.h - b.h) < .01f } }
                val touch = remember { androidx.compose.foundation.interaction.MutableInteractionSource() }
                Column(Modifier.clickable(touch, null, role = androidx.compose.ui.semantics.Role.Button) { keep(p.panels) }, Arrangement.spacedBy(4.dp), Alignment.CenterHorizontally) { Mini(p.panels, if (wide) Modifier.size(82.dp, 42.dp) else Modifier.size(42.dp, 74.dp), wide, same); Txt(p.name, 12, if (same) accent else room.soft, lines = 1) } }
        }
        Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()), Arrangement.spacedBy(6.dp)) {
            Layouts.kinds.filter { !remote || it.first != "screen" }.forEach { (k, n, i) -> val on = panels.any { it.kind == k }
                Pill(n, i, { if (on) { if (panels.count { it.kind != "bar" } > 1) keep(panels.filter { it.kind != k }) else Lanora.say("One panel has to stay") } else { keep(panels + fresh(k)); choose(k) } }, back = if (on) accent.copy(alpha = .16f) else room.ink.copy(alpha = .06f), ink = if (on) accent else room.soft, says = (if (on) "Hide " else "Add ") + n, tall = 38.dp) }
        }
        if (one != null && one.kind != "screen") Row(verticalAlignment = Alignment.CenterVertically) { Ico("blend", 19.dp, room.soft); Txt("See-through", 14, room.soft, modifier = Modifier.padding(start = 9.dp).widthIn(min = 92.dp)); Amount((1 - one.alpha) / .8f, "See-through", Modifier.weight(1f)) { v -> keep(panels.map { if (it.kind == one.kind) it.copy(alpha = 1 - v * .8f) else it }) } }
        if (one?.kind == "pad") {
            Row(verticalAlignment = Alignment.CenterVertically) { Ico("speed", 19.dp, room.soft); Txt("Speed", 14, room.soft, modifier = Modifier.padding(start = 9.dp).widthIn(min = 92.dp)); Amount((speed - .4f) / 2f, "Pointer speed", Modifier.weight(1f)) { faster(.4f + it * 2f) } }
            Row(verticalAlignment = Alignment.CenterVertically) { Ico("mouse", 19.dp, room.soft); Txt("Left and right button", 14, room.soft, modifier = Modifier.padding(start = 9.dp).weight(1f)); Toggle(buttons, "Left and right button", twoButtons) }
        }
    }
}
/** Where a panel lands when it is added: in the middle, on top, ready to be moved. */
private fun fresh(kind: String) = when (kind) { "screen" -> Panel(kind, 0f, 0f, 1f, .36f); "pad" -> Panel(kind, .1f, .4f, .8f, .4f); "keys" -> Panel(kind, .05f, .42f, .9f, .22f); "media" -> Panel(kind, .1f, .46f, .8f, .1f).let { it.copy(h = .14f) }; else -> Panel(kind, .05f, .42f, .9f, .2f) }

@Composable fun Toggle(on: Boolean, says: String, change: (Boolean) -> Unit) {
    val at by animateFloatAsState(if (on) 1f else 0f, spring(.75f, 700f), label = "toggle"); val light = accent; val r = room; val touch = remember { androidx.compose.foundation.interaction.MutableInteractionSource() }
    Canvas(Modifier.size(50.dp, 30.dp).semantics { contentDescription = says; selected = on }.clickable(touch, null, role = androidx.compose.ui.semantics.Role.Switch) { change(!on) }) {
        val c = androidx.compose.ui.geometry.CornerRadius(size.height / 2); drawRoundRect(r.ink.copy(alpha = .14f), cornerRadius = c); drawRoundRect(light.copy(alpha = at), cornerRadius = c); drawCircle(if (r.dark && on) Color(0xFF12151D) else Color.White, size.height * .36f, Offset(size.height / 2 + (size.width - size.height) * at, size.height / 2))
    }
}
