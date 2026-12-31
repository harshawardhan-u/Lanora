package app.lanora.ui

import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.lerp
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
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
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import app.lanora.Lanora
import app.lanora.link.Finder
import app.lanora.link.Found
import app.lanora.link.PORT
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.withContext

/** First time: find the laptop, and check that both screens show the same number. */
@Composable fun Welcome() {
    var found by remember { mutableStateOf(listOf<Found>()) }; var typing by remember { mutableStateOf(false) }; var address by remember { mutableStateOf("") }; var busy by remember { mutableStateOf(false) }; val pair = Lanora.pairing
    LaunchedEffect(pair == null) { while (pair == null) { withContext(Dispatchers.IO) { runCatching { Finder.look(1500) { f -> Lanora.main.post { found = (found.filter { it.id != f.id } + f).sortedBy { it.name } } } } }; delay(900) } }
    LaunchedEffect(Lanora.trouble, pair) { busy = false }
    LaunchedEffect(found, typing) { if (!typing && !busy) Lanora.joinAlone(found) } // one laptop is waiting for a phone: go there
    fun typed() { val p = address.split(":"); if (p[0].isNotEmpty()) { busy = true; Lanora.pair(p[0], p.getOrNull(1)?.toIntOrNull()?.takeIf { it in 1..65535 } ?: PORT) } }
    val more = Lanora.adding; androidx.activity.compose.BackHandler(more) { if (pair != null) Lanora.cancelPair() else Lanora.stopAdding() }
    Box(Modifier.fillMaxSize().backdrop()) {
        Column(Modifier.fillMaxSize().statusBarsPadding().navigationBarsPadding().imePadding().verticalScroll(rememberScrollState()).padding(28.dp, 24.dp), Arrangement.spacedBy(20.dp, Alignment.CenterVertically), Alignment.CenterHorizontally) {
            if (pair != null) {
                Txt("Is this number on your laptop?", 22, align = TextAlign.Center, wide = true)
                Box(Modifier.widthIn(max = 400.dp).fillMaxWidth().lit(accent, { 0f }, room, 24.dp).then(if (pair.mine) Modifier.runner(accent, 24.dp) else Modifier).padding(12.dp, 44.dp), Alignment.Center) { Txt(pair.number, 46, align = TextAlign.Center, lines = 1, wide = true) }
                if (pair.mine) Txt("Now press Yes on the laptop too.", 17, room.soft, align = TextAlign.Center) else {
                    Txt("The same number means nobody is in between.", 17, room.soft, align = TextAlign.Center)
                    Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) { Pill("No", "x", { Lanora.cancelPair() }, tall = 56.dp); Main("Yes, the same", "check", { Lanora.sayMatch() }, Modifier.ready(), tall = 56.dp) }
                }
            } else {
                Finding(Modifier.size(210.dp, 132.dp))
                Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(6.dp)) { Txt(if (more) "One more laptop" else "Your laptop, in your hand", 25, align = TextAlign.Center, wide = true); Txt(if (more) "Open Lanora on the other laptop and press “Add”. This phone finds it by itself." else "Open Lanora on the laptop and press “Add your phone or TV”. This phone finds it by itself.", 17, room.soft, align = TextAlign.Center) }
                Column(Modifier.widthIn(max = 460.dp).fillMaxWidth(), Arrangement.spacedBy(10.dp)) {
                    found.filter { f -> f.adding || Lanora.laptops.none { it.id == f.id } }.forEachIndexed { n, f -> Choice("laptop", f.name, if (busy) "Connecting…" else if (f.adding) "Ready to add" else "Press “Add” on the laptop first", enabled = !busy, modifier = Modifier.ready(n == 0)) { busy = true; Lanora.pair(f.host, f.port) } }
                    if (found.none { f -> f.adding || Lanora.laptops.none { it.id == f.id } }) Hint("wifi", if (more) "Looking for another laptop on this Wi-Fi…" else "Looking for your laptop on this Wi-Fi…")
                    Lanora.trouble?.let { Txt(it, 16, Red, true, Modifier.fillMaxWidth().padding(6.dp, 4.dp), TextAlign.Center) }
                    if (typing) Field(address, { address = it.trim().take(60) }, "Address, like 192.168.0.6", Modifier.fillMaxWidth(), keyboard = KeyboardType.Uri, done = ::typed) { Pill(null, "next", ::typed, back = room.ink, says = "Connect", tall = 42.dp) }
                    else Pill("It’s not in the list", null, { typing = true }, Modifier.align(Alignment.CenterHorizontally), back = androidx.compose.ui.graphics.Color.Transparent, ink = room.soft)
                }
            }
        }
        if (more && pair == null) Pill(null, "back", { Lanora.stopAdding() }, Modifier.statusBarsPadding().padding(12.dp), back = androidx.compose.ui.graphics.Color.Transparent, says = "Back")
    }
}

/** A field of dots, and a light that sweeps over it while it looks around. */
@Composable private fun Finding(modifier: Modifier) {
    val t by rememberInfiniteTransition(label = "find").animateFloat(0f, 1f, infiniteRepeatable(tween(2600, easing = LinearEasing)), label = "sweep"); val light = accent; val r = room
    Canvas(modifier) {
        val gap = 15.dp.toPx(); val cols = (size.width / gap).toInt(); val rows = (size.height / gap).toInt(); val x0 = (size.width - (cols - 1) * gap) / 2; val y0 = (size.height - (rows - 1) * gap) / 2; val mid = Offset(size.width / 2, size.height / 2); val wave = t * size.width * .72f
        for (j in 0 until rows) for (i in 0 until cols) { val p = Offset(x0 + i * gap, y0 + j * gap); val d = (p - mid).getDistance(); val near = (1 - kotlin.math.abs(d - wave) / (gap * 2.4f)).coerceIn(0f, 1f) * (1 - t * .6f); val rest = (1 - d / (size.width * .56f)).coerceIn(0f, 1f); drawCircle(lerp(r.ink.copy(alpha = .28f * rest), light, near).let { it.copy(alpha = maxOf(.28f * rest, near)) }, (1.3f + 2.1f * near).dp.toPx(), p) }
        val u = 2.5f * density; val a = Offset(mid.x - 5.6f * u, mid.y - 9.2f * u); val p = Path().apply { moveTo(a.x, a.y); lineTo(a.x, a.y + 17 * u); lineTo(a.x + 4.2f * u, a.y + 13.2f * u); lineTo(a.x + 7 * u, a.y + 19.4f * u); lineTo(a.x + 9.8f * u, a.y + 18.2f * u); lineTo(a.x + 7.1f * u, a.y + 12.2f * u); lineTo(a.x + 12.6f * u, a.y + 12 * u); close() }
        drawPath(p, r.low, style = Stroke(5 * density, join = StrokeJoin.Round)); drawPath(p, if (r.dark) r.ink else Color.White); if (!r.dark) drawPath(p, r.ink, style = Stroke(1.6f * density, join = StrokeJoin.Round))
    }
}
