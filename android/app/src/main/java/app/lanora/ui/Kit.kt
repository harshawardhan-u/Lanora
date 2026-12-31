package app.lanora.ui

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.spring
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.focusGroup
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsFocusedAsState
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicText
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawWithCache
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusProperties
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.RoundRect
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.PathMeasure
import androidx.compose.ui.graphics.PointMode
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.scale
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.PathParser
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.key.Key
import androidx.compose.ui.input.key.KeyEventType
import androidx.compose.ui.input.key.key
import androidx.compose.ui.input.key.onPreviewKeyEvent
import androidx.compose.ui.input.key.type
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.input.VisualTransformation
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import app.lanora.R
import app.lanora.Lanora

/** Graphite and thin lines. The only strong colours belong to the commands. */
class Room(val dark: Boolean, val top: Color, val low: Color, val panel: Color, val raise: Color, val field: Color, val ink: Color, val soft: Color, val line: Color)
val Graphite = Room(true, Color(0xFF171A23), Color(0xFF0B0D12), Color(0xFF181B24), Color(0xFF242936), Color(0xFF10131A), Color(0xFFF0F2F7), Color(0xFF99A1B3), Color(0x1AFFFFFF))
val Frost = Room(false, Color(0xFFF1F3F7), Color(0xFFE2E6ED), Color(0xFFFFFFFF), Color(0xFFE9ECF2), Color(0xFFF1F3F7), Color(0xFF14171F), Color(0xFF596274), Color(0x1A101828))
val room get() = if (Lanora.look == "day") Frost else Graphite

/** The one colour people choose for themselves: it lights up the mouse pad, the pointer and whatever is switched on. */
val Lights = linkedMapOf("ice" to (Color(0xFF8FB4FF) to Color(0xFF3A6BE0)), "mint" to (Color(0xFF6FE3C4) to Color(0xFF0F8F73)), "violet" to (Color(0xFFB79BFF) to Color(0xFF7448E0)), "amber" to (Color(0xFFFFC36B) to Color(0xFFB4700A)), "rose" to (Color(0xFFFF93AE) to Color(0xFFD03A63)))
fun lightOf(name: String) = (Lights[name] ?: Lights.getValue("ice")).let { if (room.dark) it.first else it.second }
val accent get() = lightOf(Lanora.light)

private val Hues = linkedMapOf("tomato" to (Color(0xFFFF7A66) to Color(0xFFD9452F)), "mustard" to (Color(0xFFFFC05C) to Color(0xFFB97A08)), "teal" to (Color(0xFF4FD8C4) to Color(0xFF0E8C7C)), "plum" to (Color(0xFFC08CFF) to Color(0xFF8246D2)), "sky" to (Color(0xFF74B4FF) to Color(0xFF2A78D0)), "moss" to (Color(0xFFA6DB6C) to Color(0xFF528A1C)), "blush" to (Color(0xFFFF9CC2) to Color(0xFFCB4680)), "ink" to (Color(0xFFA7B0C4) to Color(0xFF566077)))
val Colours get() = Hues.mapValues { if (room.dark) it.value.first else it.value.second }
val Pictures = listOf("spark", "folder", "download", "film", "music", "image", "globe", "mail", "note", "book", "print", "code", "game", "camera", "calendar", "news", "bag", "cloud", "coffee", "house", "heart", "star")
val Red get() = if (room.dark) Color(0xFFFF6B5E) else Color(0xFFD13B2E); val Good get() = if (room.dark) Color(0xFF6FE3A5) else Color(0xFF1C8F57)
fun colourOf(name: String) = Colours[name] ?: Colours.getValue("teal")
fun on(back: Color) = if (.299f * back.red + .587f * back.green + .114f * back.blue > .56f) Color(0xFF12151D) else Color(0xFFFFFFFF)

val Anek = FontFamily(Font(R.font.anek_regular), Font(R.font.anek_semibold, FontWeight.SemiBold)); val Wide = FontFamily(Font(R.font.anek_wide))
/** A TV is looked at from far away, so everything grows a little. */
private val far get() = if (Lanora.tv) 1.15f else 1f

@Composable fun Txt(text: String, size: Int = 16, color: Color = room.ink, bold: Boolean = false, modifier: Modifier = Modifier, align: TextAlign = TextAlign.Start, lines: Int = Int.MAX_VALUE, wide: Boolean = false) =
    BasicText(text, modifier, TextStyle(color, (size * far).sp, if (bold && !wide) FontWeight.SemiBold else FontWeight.Normal, fontFamily = if (wide) Wide else Anek, textAlign = align, lineHeight = (size * far * if (wide) 1.24f else 1.36f).sp), overflow = TextOverflow.Ellipsis, maxLines = lines)

private val parsed = HashMap<String, Path>()
@Composable fun Ico(name: String, size: Dp = 22.dp, color: Color = room.ink, weight: Float = 1.8f, modifier: Modifier = Modifier) {
    val path = parsed.getOrPut(name) { PathParser().parsePathString(IconPaths[name] ?: IconPaths.getValue("spark")).toPath() }
    Canvas(modifier.size(size)) { scale(this.size.width / 24f, Offset.Zero) { drawPath(path, color, style = Stroke(weight, cap = StrokeCap.Round, join = StrokeJoin.Round)) } }
}

/** A sheet of dark glass: flat, with one thin line around it. */
fun Modifier.glass(radius: Dp = 18.dp, back: Color = room.panel, line: Color = room.line) = clip(RoundedCornerShape(radius)).background(back).border(1.dp, line, RoundedCornerShape(radius))

@Composable fun Pill(text: String?, icon: String?, onClick: () -> Unit, modifier: Modifier = Modifier, back: Color = room.ink.copy(alpha = if (room.dark) .08f else .06f), ink: Color = if (back.alpha > .5f) on(back) else room.ink, says: String? = null, tall: Dp = 48.dp, enabled: Boolean = true) {
    val touch = remember { MutableInteractionSource() }; val pressed by touch.collectIsPressedAsState(); val focused by touch.collectIsFocusedAsState(); val shape = RoundedCornerShape(tall * .29f)
    val small by animateFloatAsState(if (pressed) .96f else 1f, spring(.6f, 1100f), label = "press")
    Row(modifier.graphicsLayer { scaleX = small; scaleY = small; alpha = if (enabled) 1f else .4f }.clip(shape).background(back).then(if (focused && Lanora.tv) Modifier.border(3.dp, accent, shape) else Modifier)
        .clickable(touch, null, enabled, role = Role.Button, onClick = onClick).then(if (says != null || text == null) Modifier.semantics { contentDescription = says ?: icon ?: "" } else Modifier)
        .height(tall).then(if (text == null) Modifier.size(tall) else Modifier.padding(start = tall * .34f, end = tall * .38f)), Arrangement.Center, Alignment.CenterVertically) {
        if (icon != null) Ico(icon, tall * .42f, ink)
        if (text != null) Txt(text, 16, ink, true, Modifier.padding(start = if (icon != null) 9.dp else 0.dp), lines = 1)
    }
}
/** The one button that matters most on a page. */
@Composable fun Main(text: String?, icon: String?, onClick: () -> Unit, modifier: Modifier = Modifier, says: String? = null, tall: Dp = 48.dp) = Pill(text, icon, onClick, modifier, room.ink, if (room.dark) Color(0xFF12151D) else Color.White, says, tall)

@Composable fun Field(value: String, change: (String) -> Unit, hint: String, modifier: Modifier = Modifier, secret: Boolean = false, action: ImeAction = ImeAction.Done, keyboard: KeyboardType = KeyboardType.Text, done: () -> Unit = {}, trailing: @Composable () -> Unit = {}) {
    BasicTextField(value, change, modifier, textStyle = TextStyle(room.ink, 17.sp, fontFamily = Anek), singleLine = true, cursorBrush = SolidColor(accent), visualTransformation = if (secret) PasswordVisualTransformation() else VisualTransformation.None,
        keyboardOptions = KeyboardOptions(keyboardType = if (secret) KeyboardType.Password else keyboard, imeAction = action), keyboardActions = KeyboardActions { done() }) { inner ->
        Row(Modifier.glass(16.dp, room.field).height(54.dp).padding(start = 18.dp, end = 6.dp), verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.weight(1f)) { if (value.isEmpty()) Txt(hint, 17, room.soft, lines = 1); inner() }
            trailing()
        }
    }
}

/**
 * Touches stop here and never reach what lies behind: listening is enough for that. Never consume them here.
 * A finger always moves a little, and a button inside gives up when somebody else takes that movement.
 */
fun Modifier.solid() = pointerInput(Unit) { awaitPointerEventScope { while (true) awaitPointerEvent() } }

/** Presses at once, and again and again while held, like a real key. */
fun Modifier.keyPress(down: (Boolean) -> Unit, press: () -> Unit) = pointerInput(Unit) {
    awaitEachGesture {
        awaitFirstDown().consume(); down(true); press(); var wait = 420L
        while (true) { val e = withTimeoutOrNull(wait) { awaitPointerEvent() }; if (e == null) { press(); wait = 65L } else { e.changes.forEach { it.consume() }; if (e.changes.none { it.pressed }) break } }
        down(false)
    }
}

// ---- What lies behind everything: a quiet field of dots, with a little light coming in from above
fun Modifier.backdrop() = composedBackdrop(room, accent)
private fun Modifier.composedBackdrop(r: Room, light: Color) = drawWithCache {
    val gap = 24.dp.toPx(); val dots = ArrayList<Offset>(); var y = gap / 2; while (y < size.height) { var x = gap / 2; while (x < size.width) { dots += Offset(x, y); x += gap }; y += gap }
    val base = Brush.verticalGradient(listOf(r.top, r.low)); val reach = maxOf(size.width, size.height) * .62f; val at = Offset(size.width * .82f, -reach * .18f)
    val glow = Brush.radialGradient(listOf(light.copy(alpha = if (r.dark) .20f else .22f), light.copy(alpha = if (r.dark) .06f else .07f), Color.Transparent), at, reach); val dot = r.ink.copy(alpha = if (r.dark) .055f else .08f)
    onDrawBehind { drawRect(base); drawRect(glow); drawPoints(dots, PointMode.Points, dot, 1.6.dp.toPx(), StrokeCap.Round) }
}

// ---- Commands
/** A dark glass tile, lit from one corner in its own colour. While it works, a light runs along its edge. */
@Composable fun Tile(name: String, icon: String, color: Color, modifier: Modifier = Modifier, busy: Boolean = false, dim: Boolean = false, onLong: (() -> Unit)? = null, onClick: () -> Unit) {
    val touch = remember { MutableInteractionSource() }; val pressed by touch.collectIsPressedAsState(); val focused by touch.collectIsFocusedAsState(); val feel = LocalHapticFeedback.current; val lit = pressed || busy || focused && Lanora.tv
    val glow by animateFloatAsState(if (lit) 1f else 0f, tween(if (lit) 90 else 420), label = "glow"); val size by animateFloatAsState(if (pressed) .97f else if (focused && Lanora.tv) 1.05f else 1f, spring(.65f, 800f), label = "size")
    Box(modifier.graphicsLayer { scaleX = size; scaleY = size; alpha = if (dim) .5f else 1f }.lit(color, { glow }, room).then(if (busy) Modifier.runner(color) else Modifier)
        .combinedClickable(touch, null, role = Role.Button, onLongClick = onLong?.let { { feel.performHapticFeedback(HapticFeedbackType.LongPress); it() } }, onLongClickLabel = "Change", onClick = { feel.performHapticFeedback(HapticFeedbackType.ContextClick); onClick() }).padding(16.dp, 15.dp)) {
        Ico(icon, if (Lanora.tv) 30.dp else 25.dp, color, 1.8f)
        Txt(name, 17, room.ink, true, Modifier.align(Alignment.BottomStart), lines = 2)
    }
}
fun Modifier.lit(color: Color, glow: () -> Float, r: Room, radius: Dp = 20.dp) = clip(RoundedCornerShape(radius)).drawWithCache {
    val c = CornerRadius(radius.toPx()); val edge = 1.dp.toPx(); val hair = Stroke(edge); val most = Brush.radialGradient(listOf(color.copy(alpha = if (r.dark) .30f else .24f), color.copy(alpha = if (r.dark) .09f else .07f), Color.Transparent), Offset(size.width * .06f, 0f), maxOf(size.width, size.height) * 1.05f)
    val line = Brush.linearGradient(0f to color.copy(alpha = .62f), .55f to r.line, 1f to r.line, start = Offset.Zero, end = Offset(size.width, size.height)); val box = Size(size.width - edge, size.height - edge); val at = Offset(edge / 2, edge / 2)
    onDrawBehind { val g = glow(); drawRect(r.panel); drawRect(most, alpha = .62f + .38f * g); drawRoundRect(line, at, box, c, style = hair); if (g > 0f) drawRoundRect(color.copy(alpha = .75f * g), at, box, c, style = Stroke(1.6.dp.toPx())) }
}
@Composable fun Modifier.runner(color: Color, radius: Dp = 20.dp): Modifier {
    val turn by rememberInfiniteTransition(label = "run").animateFloat(0f, 1f, infiniteRepeatable(tween(1900, easing = LinearEasing), RepeatMode.Restart), label = "turn")
    return drawWithCache {
        val e = 1.4.dp.toPx(); val path = Path().apply { addRoundRect(RoundRect(e, e, size.width - e, size.height - e, CornerRadius(radius.toPx() - e))) }; val m = PathMeasure().apply { setPath(path, true) }; val piece = Path(); val all = m.length
        onDrawWithContent {
            drawContent(); val from = turn * all
            val n = 16; for (k in 0 until n) { piece.reset(); val a = (from + all * .016f * k) % all; m.getSegment(a, minOf(all, a + all * .0165f), piece); drawPath(piece, lerpWhite(color, .7f * k / n).copy(alpha = (k + 1f) / n), style = Stroke(2.6.dp.toPx())) }
        }
    }
}
private fun lerpWhite(c: Color, t: Float) = Color(c.red + (1 - c.red) * t, c.green + (1 - c.green) * t, c.blue + (1 - c.blue) * t)

/** A panel that rises from below. One thing at a time. */
@Composable fun Sheet(close: () -> Unit, content: @Composable ColumnScope.() -> Unit) {
    val up = remember { Animatable(0f) }; LaunchedEffect(Unit) { up.animateTo(1f, spring(.9f, 420f)) }; val shape = RoundedCornerShape(24.dp)
    // A remote's Back button would first only take the focus away; here it closes the sheet at once.
    Box(Modifier.fillMaxSize().onPreviewKeyEvent { if (it.key != Key.Back || !Lanora.tv) false else { if (it.type == KeyEventType.KeyUp) close(); true } }) {
        Box(Modifier.fillMaxSize().graphicsLayer { alpha = up.value.coerceIn(0f, 1f) }.background(Color(if (room.dark) 0xB3050609 else 0x66202838)).clickable(remember { MutableInteractionSource() }, null, onClick = close))
        Column(Modifier.align(if (Lanora.tv) Alignment.Center else Alignment.BottomCenter).imePadding().navigationBarsPadding().padding(10.dp).focusProperties { onExit = { cancelFocusChange() } }.focusGroup().widthIn(max = 540.dp).fillMaxWidth().graphicsLayer { translationY = (1f - up.value) * 420.dp.toPx() }
            .clip(shape).background(room.panel).border(1.dp, room.line, shape).clickable(remember { MutableInteractionSource() }, null) { }
            .verticalScroll(rememberScrollState()).padding(22.dp, 22.dp, 22.dp, 20.dp), Arrangement.spacedBy(16.dp), content = content)
    }
}

/** On a TV, the remote's OK button should work at once: this is what it presses first. */
@Composable fun Modifier.ready(yes: Boolean = true): Modifier {
    if (!Lanora.tv || !yes) return this
    val me = remember { FocusRequester() }; LaunchedEffect(Unit) { kotlinx.coroutines.delay(350); runCatching { me.requestFocus() } }
    return focusRequester(me)
}

/** A big, plain choice with one line of explanation. */
@Composable fun Choice(icon: String, title: String, text: String?, picked: Boolean = false, enabled: Boolean = true, modifier: Modifier = Modifier, onClick: () -> Unit) {
    val touch = remember { MutableInteractionSource() }; val pressed by touch.collectIsPressedAsState(); val focused by touch.collectIsFocusedAsState(); val shape = RoundedCornerShape(16.dp)
    Row(modifier.fillMaxWidth().graphicsLayer { alpha = if (enabled) 1f else .45f }.clip(shape).background(if (picked) accent.copy(alpha = .12f) else room.ink.copy(alpha = if (pressed) .12f else .05f)).border(if (focused && Lanora.tv) 3.dp else 1.dp, if (picked || focused && Lanora.tv) accent else room.line, shape)
        .clickable(touch, null, enabled, role = Role.Button, onClick = onClick).padding(16.dp, 13.dp), verticalAlignment = Alignment.CenterVertically) {
        Ico(icon, 24.dp, if (picked) accent else room.ink); Column(Modifier.padding(start = 16.dp).weight(1f)) { Txt(title, 17, bold = true); if (text != null) Txt(text, 14, room.soft) }
        if (picked) Ico("check", 20.dp, accent, 2.4f)
    }
}
@Composable fun Hint(icon: String, text: String, color: Color = room.soft) = Row(Modifier.fillMaxWidth().glass(16.dp, room.field).padding(16.dp, 14.dp)) { Ico(icon, 22.dp, color); Txt(text, 15, room.soft, modifier = Modifier.padding(start = 14.dp)) }

/** From a little to a lot. */
@Composable fun Amount(value: Float, says: String, modifier: Modifier = Modifier, change: (Float) -> Unit) {
    val light = accent; val ink = room.ink; var wide by remember { mutableStateOf(1) }; val now by androidx.compose.runtime.rememberUpdatedState(change)
    Canvas(modifier.heightIn(min = 40.dp).height(40.dp).onSizeChanged { wide = it.width }.semantics { contentDescription = says }.pointerInput(Unit) {
        val edge = 10.dp.toPx(); fun at(x: Float) = ((x - edge) / (wide - 2 * edge)).coerceIn(0f, 1f)
        awaitEachGesture { val d = awaitFirstDown(); d.consume(); now(at(d.position.x)); while (true) { val e = awaitPointerEvent(); val c = e.changes.firstOrNull { it.pressed } ?: break; c.consume(); now(at(c.position.x)) } }
    }) {
        val edge = 10.dp.toPx(); val y = size.height / 2; val x = edge + (size.width - 2 * edge) * value.coerceIn(0f, 1f); val t = 4.dp.toPx()
        drawLine(ink.copy(alpha = .16f), Offset(edge, y), Offset(size.width - edge, y), t, StrokeCap.Round); drawLine(light, Offset(edge, y), Offset(x, y), t, StrokeCap.Round); drawCircle(light.copy(alpha = .22f), 13.dp.toPx(), Offset(x, y)); drawCircle(ink, 7.dp.toPx(), Offset(x, y))
    }
}

@Composable fun BoxScope.Toast() {
    val text = Lanora.note; var shown by remember { mutableStateOf("") }; if (text != null) shown = text
    LaunchedEffect(text) { if (text != null) { kotlinx.coroutines.delay(3400); Lanora.note = null } }
    val a by animateFloatAsState(if (text != null) 1f else 0f, tween(200), label = "toast")
    if (a > 0f) Row(Modifier.align(Alignment.BottomCenter).navigationBarsPadding().imePadding().padding(24.dp, 0.dp, 24.dp, 84.dp).graphicsLayer { alpha = a; translationY = (1 - a) * 16.dp.toPx() }.glass(14.dp, room.raise).padding(18.dp, 11.dp)) { Txt(shown, 15, room.ink, true, align = TextAlign.Center) }
}
