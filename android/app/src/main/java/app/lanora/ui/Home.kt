package app.lanora.ui

import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.interaction.collectIsFocusedAsState
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.lazy.grid.GridItemSpan
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.layout.boundsInRoot
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import app.lanora.link.Radio
import app.lanora.Cmd
import app.lanora.Lanora
import app.lanora.link.Finder
import app.lanora.mirror.Mirror
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

/** Where on the screen the pressed tile was, so the live picture can grow out of it. */
object Origin { var rect: Rect? = null; var cmd: Cmd? = null }

@Composable fun Home() {
    var sheet by remember { mutableStateOf<String?>(null) }; var chosen by remember { mutableStateOf<Cmd?>(null) }; val places = remember { HashMap<String, Rect>() }; val dp = LocalDensity.current.density
    fun press(c: Cmd) { Origin.rect = places[c.id]; Origin.cmd = c; chosen = c; if (Lanora.streamOf(c) != null) sheet = "stream" else Lanora.press(c) }
    fun control() { Origin.rect = places[""]; Origin.cmd = null; Lanora.wholeLaptop() }
    val wide = LocalConfiguration.current.let { it.screenWidthDp > it.screenHeightDp }; val side = if (Lanora.tv) 52.dp else 20.dp; val gap = if (Lanora.tv) 16.dp else 12.dp; var foot by remember { mutableIntStateOf(0) }; val knobs = remember { HashMap<String, FocusRequester>() }
    Box(Modifier.fillMaxSize().backdrop()) {
        LazyVerticalGrid(GridCells.Adaptive(if (Lanora.tv) 200.dp else 150.dp), Modifier.fillMaxSize().windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Horizontal + WindowInsetsSides.Top)), contentPadding = PaddingValues(side, if (wide) 14.dp else 22.dp, side, (foot / dp).dp + 6.dp), horizontalArrangement = Arrangement.spacedBy(gap), verticalArrangement = Arrangement.spacedBy(gap)) {
            item("head", { GridItemSpan(maxLineSpan) }) {
                Row(Modifier.fillMaxWidth().padding(bottom = if (wide) 2.dp else 8.dp), verticalAlignment = Alignment.CenterVertically) {
                    val touch = remember { MutableInteractionSource() }; val focused by touch.collectIsFocusedAsState()
                    Column(Modifier.weight(1f).clip(RoundedCornerShape(12.dp)).then(if (focused && Lanora.tv) Modifier.background(room.ink.copy(alpha = .1f)) else Modifier).clickable(touch, null, role = Role.Button) { sheet = "laptops" }.semantics { contentDescription = "Your laptops" }) {
                        Row(verticalAlignment = Alignment.CenterVertically) { Txt(Lanora.laptop?.name ?: "Laptop", 25, lines = 1, wide = true, modifier = Modifier.weight(1f, false)); Ico("down", 20.dp, room.soft, 2.2f, Modifier.padding(start = 8.dp, end = 4.dp)) }
                        Row(Modifier.padding(top = 3.dp), verticalAlignment = Alignment.CenterVertically) { val c = if (Lanora.online) Good else room.soft; Box(Modifier.size(15.dp).clip(CircleShape).background(c.copy(alpha = .2f)), Alignment.Center) { Box(Modifier.size(7.dp).clip(CircleShape).background(c)) }; Txt(if (Lanora.online) "Connected" else "Looking for it…", 15, room.soft, modifier = Modifier.padding(start = 7.dp), lines = 1) }
                    }
                    Pill(null, "settings", { sheet = "settings" }, back = Color.Transparent, says = "Settings")
                }
            }
            item("control", { GridItemSpan(if (wide && maxLineSpan > 3) 2 else maxLineSpan) }) { Control(wide, Modifier.height(if (Lanora.tv) 130.dp else if (wide) 112.dp else 132.dp).onGloballyPositioned { places[""] = it.boundsInRoot() }.focusRequester(knobs.getOrPut("") { FocusRequester() }), ::control) }
            if (!(wide && Lanora.commands.isNotEmpty())) item("title", { GridItemSpan(maxLineSpan) }) { Row(Modifier.fillMaxWidth().padding(top = 10.dp, bottom = 0.dp), verticalAlignment = Alignment.CenterVertically) { Txt("Commands", 17, wide = true, modifier = Modifier.weight(1f)); if (!Lanora.tv) Where { sheet = "where" } } }
            items(Lanora.commands, { it.id }) { c ->
                Tile(c.name, c.icon, colourOf(c.color), Modifier.fillMaxWidth().height(if (Lanora.tv) 130.dp else 112.dp).animateItem().onGloballyPositioned { places[c.id] = it.boundsInRoot() }.focusRequester(knobs.getOrPut(c.id) { FocusRequester() }),
                    busy = Lanora.run?.let { it.busy && it.command == c.id } == true, dim = !Lanora.online, onLong = { chosen = c; sheet = "edit" }) { press(c) }
            }
            if (Lanora.commands.isEmpty()) item("none", { GridItemSpan(maxLineSpan) }) { Column(Modifier.fillMaxWidth().glass(20.dp, room.panel.copy(alpha = .6f)).padding(24.dp, 26.dp), Arrangement.spacedBy(6.dp)) { Ico("spark", 26.dp, accent, modifier = Modifier.padding(bottom = 6.dp)); Txt("No commands yet", 18, bold = true); Txt("On the laptop, press “Record a command” and do something once. It shows up here as a button.", 15, room.soft) } }
        }
        // On a TV the remote always starts from the command used last.
        if (Lanora.tv) LaunchedEffect(Lanora.commands.isNotEmpty(), sheet) { if (sheet == null) { kotlinx.coroutines.delay(300); runCatching { (knobs[(chosen ?: Origin.cmd)?.id] ?: knobs[Lanora.commands.firstOrNull()?.id ?: ""])?.requestFocus() } } }
        Column(Modifier.align(Alignment.BottomCenter).fillMaxWidth().onSizeChanged { foot = it.height }.background(Brush.verticalGradient(0f to Color.Transparent, .35f to room.low.copy(alpha = .86f), 1f to room.low)).windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Horizontal)).navigationBarsPadding().imePadding().padding(side, 26.dp, side, 14.dp), Arrangement.spacedBy(10.dp), Alignment.CenterHorizontally) {
            if (Mirror.on) Row(Modifier.widthIn(max = 560.dp).fillMaxWidth().glass(18.dp).padding(16.dp, 8.dp, 8.dp, 8.dp), verticalAlignment = Alignment.CenterVertically) { Ico("eye", 21.dp, accent); Txt("Your laptop can see this phone", 15, bold = true, modifier = Modifier.weight(1f).padding(horizontal = 12.dp), lines = 2); Pill("Stop", null, { Mirror.stop() }, back = Red, tall = 40.dp) }
            Lanora.run?.let { RunCard(it, Modifier.widthIn(max = 560.dp).fillMaxWidth()) }
            if (!Lanora.tv) Row(Modifier.widthIn(max = 640.dp).fillMaxWidth(), Arrangement.spacedBy(10.dp), Alignment.Bottom) { Column(Modifier.weight(1f), Arrangement.spacedBy(8.dp)) { Wish(::press) }; if (wide && Lanora.commands.isNotEmpty()) Where(54) { sheet = "where" } }
        }
        when (sheet) {
            "settings" -> SettingsSheet { sheet = null }
            "where" -> WhereSheet { sheet = null }
            "laptops" -> LaptopsSheet { sheet = null }
            "edit" -> chosen?.let { EditSheet(it) { sheet = null } }
            "stream" -> chosen?.let { StreamSheet(it) { sheet = null } }
        }
    }
    androidx.activity.compose.BackHandler(sheet != null) { sheet = null }
}

/** The way to the control screen, with a small drawing of how you arranged it. */
@Composable private fun Control(wide: Boolean, modifier: Modifier, go: () -> Unit) {
    val touch = remember { MutableInteractionSource() }; val pressed by touch.collectIsPressedAsState(); val focused by touch.collectIsFocusedAsState(); val glow by androidx.compose.animation.core.animateFloatAsState(if (pressed || focused && Lanora.tv) 1f else 0f, label = "glow"); val light = accent; val remote = Lanora.screen != "me"
    val box = LocalConfiguration.current; val w = minOf(box.screenWidthDp, box.screenHeightDp) - 16f; val h = maxOf(box.screenWidthDp, box.screenHeightDp) - 70f
    Row(modifier.fillMaxWidth().then(if (Lanora.online) Modifier else Modifier.graphicsLayer { alpha = .55f }).lit(light, { glow }, room, 22.dp).clickable(touch, null, role = Role.Button, onClick = go).padding(18.dp, if (wide && !Lanora.tv) 11.dp else 16.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Ico(if (Lanora.tv) "monitor" else "pad", 26.dp, light, modifier = Modifier.padding(bottom = 9.dp)); Txt(if (Lanora.tv) "Show the laptop" else "Control laptop", 19, wide = true, lines = 1)
            Txt(if (Lanora.tv) "Its whole screen, right here" else if (remote) "Picture on ${Lanora.tvName ?: "the TV"}, mouse pad here" else if (Lanora.control) "Mouse pad, keys and live screen" else "Watch its screen", 14, room.soft, lines = 1)
        }
        if (!Lanora.tv) Mini(remember(remote, wide) { if (wide) Layouts.now(h, w, true, remote) else Layouts.now(w, h, false, remote) }, Modifier.padding(start = 10.dp).then(if (wide) Modifier.size(136.dp, 66.dp) else Modifier.size(50.dp, 98.dp)), wide)
    }
}

/** One app for all your laptops: switch between them here, or add one more. */
@Composable private fun LaptopsSheet(close: () -> Unit) = Sheet(close) {
    var awake by remember { mutableStateOf<Set<String>?>(null) }
    LaunchedEffect(Unit) { while (true) { val seen = HashSet<String>(); withContext(Dispatchers.IO) { runCatching { Finder.look(1300) { f -> seen += f.id; Lanora.main.post { Lanora.met(f) } } }; Lanora.laptops.forEach { l -> if (l.id !in seen && l.id != Lanora.laptop?.id && Finder.knock(l.host, l.port)) seen += l.id } }; awake = seen; kotlinx.coroutines.delay(1500) } }
    Txt("Your laptops", 21, wide = true)
    Lanora.laptops.forEach { l -> val here = l.id == Lanora.laptop?.id
        Choice("laptop", l.name, if (here) if (Lanora.online) "Connected" else "Looking for it…" else if (awake == null) "Looking for it…" else if (l.id in awake!!) "Ready" else "Not found right now", here, modifier = Modifier.ready(here)) { close(); if (!here) Lanora.use(l) }
    }
    Choice("plus", "Add another laptop", "Open Lanora on that laptop. This app stays the same.") { close(); Lanora.addAnother() }
}

/** Shows where the picture goes, and changes it. */
@Composable private fun Where(tall: Int = 38, press: () -> Unit) { val tv = Lanora.screen != "me"; Pill(Lanora.tvName ?: "This phone", if (tv) "tv" else "phone", press, Modifier.widthIn(max = 200.dp), if (tv) accent.copy(alpha = .16f) else room.ink.copy(alpha = .06f), if (tv) accent else room.ink, says = "Show on: " + (Lanora.tvName ?: "this phone"), tall = tall.dp) }

@Composable private fun Wish(go: (Cmd) -> Unit) {
    var text by remember { mutableStateOf("") }; val focus = LocalFocusManager.current; val hit = if (text.isBlank()) null else Match.find(text, Lanora.commands)
    fun send() { if (hit != null) { focus.clearFocus(); text = ""; go(hit) } else if (text.isNotBlank()) Lanora.say("I don’t know that one yet. Record it once on the laptop.") }
    if (hit != null) { val hue = colourOf(hit.color); val touch = remember { MutableInteractionSource() }; Row(Modifier.fillMaxWidth().height(50.dp).lit(hue, { .4f }, room, 15.dp).clickable(touch, null, role = Role.Button, onClick = ::send).padding(horizontal = 16.dp), Arrangement.spacedBy(11.dp), Alignment.CenterVertically) { Ico(hit.icon, 21.dp, hue); Txt(hit.name, 16, bold = true, lines = 1) } }
    Field(text, { text = it }, "What should your laptop do?", Modifier.fillMaxWidth(), action = ImeAction.Go, done = ::send) { if (hit != null) Main(null, "next", ::send, says = "Go", tall = 42.dp) else Pill(null, "next", ::send, says = "Go", tall = 42.dp) }
}

@Composable private fun WhereSheet(close: () -> Unit) = Sheet(close) {
    Txt("Where do you want to see it?", 21, wide = true)
    Choice("phone", "This phone", "Picture, mouse pad and keys, right here.", Lanora.screen == "me") { Lanora.showOn("me"); close() }
    val tvs = Lanora.seats.filter { it.kind == "tv" }
    tvs.forEach { t -> Choice("tv", t.name, if (t.online) "Ready. This phone becomes the mouse pad." else if (Lanora.laptops.size > 1) "On this TV, open Lanora and choose “${Lanora.laptop?.name}”." else "Open Lanora on this TV first.", Lanora.screen == t.id) { Lanora.showOn(t.id); close() } }
    Choice("cast", "Cast this phone to a TV", "Opens your phone’s own list of TVs. The TV then shows whatever is on this phone.") { close(); Lanora.castPhone() }
    if (tvs.isEmpty()) Hint("tv", "For a sharper picture, install Lanora on an Android TV or Google TV and add it on the laptop, just like this phone.")
}

@Composable fun StreamSheet(c: Cmd, close: () -> Unit) = Sheet(close) {
    val app = Lanora.streamOf(c) ?: ""; val tvs = Lanora.seats.filter { it.kind == "tv" }
    Txt(c.name, 21, wide = true)
    Txt("$app blocks its films from being sent from a laptop, so you would only see black. Opening it in its own app looks best.", 16, room.soft)
    Choice(if (Lanora.tv) "tv" else "phone", if (Lanora.tv) "Open $app on this TV" else "Open $app on this phone", null, modifier = Modifier.ready()) { close(); if (!Lanora.openHere(c.link)) Lanora.say("I could not open it here") }
    tvs.forEach { t -> Choice("tv", "Open $app on ${t.name}", if (t.online) null else "Open Lanora on this TV first.", enabled = t.online) { close(); Lanora.send("open", "url" to c.link, "on" to t.id); Lanora.say("Opening on ${t.name}") } }
    Choice("laptop", "Do it on the laptop anyway", null) { close(); Lanora.press(c) }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable private fun EditSheet(c: Cmd, close: () -> Unit) = Sheet(close) {
    var name by remember { mutableStateOf(c.name) }; var color by remember { mutableStateOf(c.color) }; var icon by remember { mutableStateOf(c.icon) }; var sure by remember { mutableStateOf(false) }
    fun save() { if (name.isNotBlank()) Lanora.send("edit", "id" to c.id, "name" to name.trim(), "color" to color, "icon" to icon); close() }
    Box(Modifier.fillMaxWidth(), Alignment.Center) { Tile(name.ifBlank { " " }, icon, colourOf(color), Modifier.size(176.dp, 112.dp)) { } }
    Field(name, { name = it.take(60) }, "Name", Modifier.fillMaxWidth(), done = ::save)
    Row(Modifier.widthIn(max = 380.dp).fillMaxWidth().align(Alignment.CenterHorizontally), Arrangement.spacedBy(10.dp)) { Colours.forEach { (k, v) -> Swatch(v, k == color, "Colour $k", Modifier.weight(1f)) { color = k } } }
    FlowRow(Modifier.fillMaxWidth(), Arrangement.Center) { Pictures.forEach { k -> val on = k == icon; Box(Modifier.size(43.dp).clip(RoundedCornerShape(12.dp)).background(if (on) colourOf(color).copy(alpha = .18f) else Color.Transparent).clickable(remember { MutableInteractionSource() }, null) { icon = k }.semantics { contentDescription = "Picture $k" }, Alignment.Center) { Ico(k, 21.dp, if (on) colourOf(color) else room.ink) } } }
    Column { Txt("What it does", 14, room.soft, modifier = Modifier.padding(bottom = 6.dp)); c.steps.forEachIndexed { i, s -> Row(Modifier.padding(vertical = 3.dp)) { Txt("${i + 1}", 15, colourOf(color), true, Modifier.widthIn(min = 24.dp)); Txt(s, 15) } } }
    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        Pill(if (sure) "Really delete?" else null, if (sure) null else "trash", { if (sure) { Lanora.send("delete", "id" to c.id); close() } else sure = true }, back = if (sure) Red else room.ink.copy(alpha = .06f), says = "Delete")
        if (Lanora.commands.firstOrNull()?.id != c.id) Pill("Put first", "up", { Lanora.send("order", "ids" to org.json.JSONArray(listOf(c.id) + Lanora.commands.map { it.id }.filter { it != c.id })); close() })
        Main("Save", "check", ::save, Modifier.weight(1f))
    }
}
@Composable private fun Swatch(color: Color, on: Boolean, says: String, modifier: Modifier, press: () -> Unit) { val touch = remember { MutableInteractionSource() }; val focused by touch.collectIsFocusedAsState(); Box(modifier.aspectRatio(1f).border(2.dp, if (on || focused && Lanora.tv) color else Color.Transparent, CircleShape).padding(5.dp).clip(CircleShape).background(color).clickable(touch, null, role = Role.Button, onClick = press).semantics { contentDescription = says }) }

@Composable private fun SettingsSheet(close: () -> Unit) = Sheet(close) {
    var sure by remember { mutableStateOf(false) }; val me = if (Lanora.tv) "TV" else "phone"
    Txt("Settings", 21, wide = true)
    Row(verticalAlignment = Alignment.CenterVertically) { Txt("Look", 16, bold = true, modifier = Modifier.weight(1f)); Row(Modifier.glass(14.dp, room.field).padding(4.dp), Arrangement.spacedBy(4.dp)) { listOf(Triple("evening", "moon", "Dark"), Triple("day", "sun", "Light")).forEach { (k, i, t) -> val on = (Lanora.look == "day") == (k == "day"); Pill(t, i, { Lanora.look = k; Lanora.memory.look = k }, Modifier.ready(k == "evening"), if (on) room.ink.copy(alpha = .14f) else Color.Transparent, if (on) room.ink else room.soft, tall = 38.dp) } } }
    Row(verticalAlignment = Alignment.CenterVertically) { Txt("Colour", 16, bold = true, modifier = Modifier.weight(1f)); Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) { Lights.keys.forEach { k -> Swatch(lightOf(k), Lanora.light == k, "Colour $k", Modifier.size(38.dp)) { Lanora.light = k; Lanora.memory.light = k } } } }
    if (!Lanora.tv) {
        var smooth by remember { mutableStateOf(Lanora.memory.smooth) }; fun turn(on: Boolean) { smooth = on; Radio.smooth(on) }
        Row(Modifier.clickable(remember { MutableInteractionSource() }, null) { turn(!smooth) }, verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f).padding(end = 16.dp)) { Txt("Smoother picture", 16, bold = true); Txt(if (!smooth) "Off. Saves a little battery." else if (Radio.low) "Resting now to save battery." else "Uses a little more battery. Rests by itself when the battery is low.", 14, room.soft) }
            Toggle(smooth, "Smoother picture", ::turn)
        }
    }
    if (!Lanora.tv && Lanora.online) Choice("arrange", "Arrange the control screen", "Move and resize the picture, mouse pad and keys.") { close(); Lanora.arrange = true; Origin.rect = null; Origin.cmd = null; Lanora.wholeLaptop() }
    if (!Lanora.tv && Mirror.canTap) Choice("hand", "Let the laptop use this phone", if (Mirror.fingers != null) "Tapping from the laptop is on. Press to change it." else "The laptop can always ask to see this phone. To let it tap too, switch on “Lanora” in Accessibility.") { runCatching { Lanora.app.startActivity(android.content.Intent(android.provider.Settings.ACTION_ACCESSIBILITY_SETTINGS).addFlags(android.content.Intent.FLAG_ACTIVITY_NEW_TASK)) } }
    Hint("shield", "Everything goes straight between this $me and “${Lanora.laptop?.name}” over your Wi-Fi, encrypted. No account, no cloud. This $me only talks to the laptop you paired with.", Good)
    Pill(if (sure) "Really forget this laptop?" else "Forget this laptop", "trash", { if (sure) { close(); Lanora.forget() } else sure = true }, back = if (sure) Red else room.ink.copy(alpha = .06f))
}
