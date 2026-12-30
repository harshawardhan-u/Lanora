package app.sofa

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
import app.sofa.mirror.Mirror
import app.sofa.ui.Home
import app.sofa.ui.Deck
import app.sofa.ui.Main
import app.sofa.ui.TvPicture
import app.sofa.ui.Pill
import app.sofa.ui.Sheet
import app.sofa.ui.Toast
import app.sofa.ui.Txt
import app.sofa.ui.Welcome
import app.sofa.ui.room

class MainActivity : ComponentActivity() {
    private val screen = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { Mirror.allowed(it.resultCode, it.data) }
    private val notes = registerForActivityResult(ActivityResultContracts.RequestPermission()) { if (Mirror.wanted) screen.launch(Mirror.ask(this)) }

    override fun onCreate(saved: Bundle?) {
        super.onCreate(saved)
        enableEdgeToEdge(SystemBarStyle.dark(android.graphics.Color.TRANSPARENT), SystemBarStyle.dark(android.graphics.Color.TRANSPARENT))
        setContent {
            val bars = WindowInsetsControllerCompat(window, window.decorView)
            val wide = androidx.compose.ui.platform.LocalConfiguration.current.let { it.screenWidthDp > it.screenHeightDp }
            LaunchedEffect(Sofa.look, Sofa.place, wide) {
                val live = Sofa.place == Place.Live; val bright = Sofa.look == "day" && !(live && Sofa.tv); bars.isAppearanceLightStatusBars = bright; bars.isAppearanceLightNavigationBars = bright
                bars.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
                if (live && (Sofa.tv || wide)) bars.hide(WindowInsetsCompat.Type.systemBars()) else bars.show(WindowInsetsCompat.Type.systemBars())
            }
            LaunchedEffect(Sofa.openUrl) { Sofa.openUrl?.let { Sofa.openUrl = null; if (!Sofa.openHere(it)) Sofa.say("I could not open that here") } }
            Box(Modifier.fillMaxSize()) {
                AnimatedContent(Sofa.place, transitionSpec = { if (targetState == Place.Live) EnterTransition.None togetherWith fadeOut(tween(1, 420)) else fadeIn(tween(260)) togetherWith if (initialState == Place.Live) fadeOut(tween(220)) else ExitTransition.None }, label = "place") {
                    when (it) { Place.Welcome -> Welcome(); Place.Home -> Home(); Place.Live -> if (Sofa.tv) TvPicture() else Deck() }
                }
                Toast()
                Sofa.asks?.let { who ->
                    Sheet(Mirror::refuse) {
                        Txt("Show this phone on “$who”?", 21, wide = true)
                        Txt("The laptop will see everything on this screen until you press Stop, also messages that pop up." + if (Mirror.fingers != null) " It can tap and type too." else "", 16, room.soft)
                        if (Mirror.fingers == null) Txt(if (Mirror.canTap) "It can only watch. To let it tap too, switch on “Sofa” in Android’s Accessibility settings." else "It can only watch, not touch anything.", 15, room.soft)
                        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) { Pill("No", null, Mirror::refuse); Main("Continue", "check", { Sofa.asks = null; if (Build.VERSION.SDK_INT >= 33) notes.launch(android.Manifest.permission.POST_NOTIFICATIONS) else screen.launch(Mirror.ask(this@MainActivity)) }, Modifier.weight(1f)) }
                    }
                }
            }
        }
    }
    override fun onStart() { super.onStart(); Sofa.wake() }
    override fun onStop() { super.onStop(); if (!isChangingConfigurations) { Sofa.leaveLive(); Sofa.sleep() } }
}
