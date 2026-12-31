package app.lanora

import android.content.Intent
import android.os.Build
import android.os.Bundle
import android.view.WindowManager
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.EnterTransition
import androidx.compose.animation.ExitTransition
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import app.lanora.link.Radio
import app.lanora.mirror.Mirror
import app.lanora.ui.Home
import app.lanora.ui.Deck
import app.lanora.ui.Main
import app.lanora.ui.TvPicture
import app.lanora.ui.Pill
import app.lanora.ui.Sheet
import app.lanora.ui.Toast
import app.lanora.ui.Txt
import app.lanora.ui.Welcome
import app.lanora.ui.room

class MainActivity : ComponentActivity() {
    private val screen = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { Mirror.allowed(it.resultCode, it.data) }
    private val notes = registerForActivityResult(ActivityResultContracts.RequestPermission()) { if (Mirror.wanted) screen.launch(Mirror.ask(this)) }

    override fun onCreate(saved: Bundle?) {
        super.onCreate(saved)
        if (saved == null) invited(intent)
        enableEdgeToEdge(SystemBarStyle.dark(android.graphics.Color.TRANSPARENT), SystemBarStyle.dark(android.graphics.Color.TRANSPARENT))
        setContent {
            val bars = WindowInsetsControllerCompat(window, window.decorView)
            val wide = androidx.compose.ui.platform.LocalConfiguration.current.let { it.screenWidthDp > it.screenHeightDp }
            LaunchedEffect(Lanora.look, Lanora.place, wide) {
                val live = Lanora.place == Place.Live; val bright = Lanora.look == "day" && !(live && Lanora.tv); bars.isAppearanceLightStatusBars = bright; bars.isAppearanceLightNavigationBars = bright
                bars.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
                if (live && (Lanora.tv || wide)) bars.hide(WindowInsetsCompat.Type.systemBars()) else bars.show(WindowInsetsCompat.Type.systemBars())
            }
            LaunchedEffect(Lanora.openUrl) { Lanora.openUrl?.let { Lanora.openUrl = null; if (!Lanora.openHere(it)) Lanora.say("I could not open that here") } }
            Box(Modifier.fillMaxSize()) {
                AnimatedContent(Lanora.place, transitionSpec = { if (targetState == Place.Live) EnterTransition.None togetherWith fadeOut(tween(1, 420)) else fadeIn(tween(260)) togetherWith if (initialState == Place.Live) fadeOut(tween(220)) else ExitTransition.None }, label = "place") {
                    when (it) { Place.Welcome -> Welcome(); Place.Home -> Home(); Place.Live -> if (Lanora.tv) TvPicture() else Deck() }
                }
                Toast()
                Lanora.asks?.let { who ->
                    Sheet(Mirror::refuse) {
                        Txt("Show this phone on “$who”?", 21, wide = true)
                        Txt("The laptop will see everything on this screen until you press Stop, also messages that pop up." + if (Mirror.fingers != null) " It can tap and type too." else "", 16, room.soft)
                        if (Mirror.fingers == null) Txt(if (Mirror.canTap) "It can only watch. To let it tap too, switch on “Lanora” in Android’s Accessibility settings." else "It can only watch, not touch anything.", 15, room.soft)
                        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) { Pill("No", null, Mirror::refuse); Main("Continue", "check", { Lanora.asks = null; if (Build.VERSION.SDK_INT >= 33) notes.launch(android.Manifest.permission.POST_NOTIFICATIONS) else screen.launch(Mirror.ask(this@MainActivity)) }, Modifier.weight(1f)) }
                    }
                }
            }
        }
    }
    override fun onNewIntent(intent: Intent) { super.onNewIntent(intent); invited(intent) }
    private fun invited(i: Intent?) { val u = i?.data ?: return; if (i.action == Intent.ACTION_VIEW && u.scheme == "lanora" && i.flags and Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY == 0) Lanora.invited(u); i.data = null } // once, not again when the app is opened later
    override fun onStart() { super.onStart(); Radio.front(true); Lanora.shown(this) }
    override fun onStop() { super.onStop(); Radio.front(false); if (!isChangingConfigurations) Lanora.hidden(this) }
}
