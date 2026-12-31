package app.lanora.mirror

import android.accessibilityservice.AccessibilityService
import android.accessibilityservice.GestureDescription
import android.content.Intent
import android.graphics.Path
import android.os.Build
import android.os.Bundle
import android.view.WindowManager
import android.view.accessibility.AccessibilityEvent
import android.view.accessibility.AccessibilityNodeInfo
import app.lanora.Lanora
import org.json.JSONObject

/** The laptop's fingers on this phone. The person switches this on in Android's Accessibility settings. */
class Hands : AccessibilityService(), Fingers {
    override fun onServiceConnected() { Mirror.fingers = this; if (Mirror.on) Mirror.hello() }
    override fun onUnbind(intent: Intent?): Boolean { Mirror.fingers = null; if (Mirror.on) Mirror.hello(); return super.onUnbind(intent) }
    override fun onAccessibilityEvent(event: AccessibilityEvent?) { }
    override fun onInterrupt() { }

    private var stroke: GestureDescription.StrokeDescription? = null; private var atX = 0f; private var atY = 0f; private var toX = 0f; private var toY = 0f; private var down = false; private var moving = false; private val main get() = Lanora.main
    private fun full() = getSystemService(WindowManager::class.java).let { w -> if (Build.VERSION.SDK_INT >= 30) w.maximumWindowMetrics.bounds.let { it.width() to it.height() } else android.graphics.Point().also { @Suppress("DEPRECATION") w.defaultDisplay.getRealSize(it) }.let { it.x to it.y } }

    override fun handle(m: JSONObject) {
        val (w, h) = full(); val x = (m.optDouble("x", .5) * (w - 1)).toFloat().coerceIn(0f, w - 1f); val y = (m.optDouble("y", .5) * (h - 1)).toFloat().coerceIn(0f, h - 1f)
        when (m.optString("t")) {
            "touch" -> when (m.optString("a")) {
                "down" -> { atX = x; atY = y; toX = x; toY = y; down = true; stroke = null; step() }
                "move" -> { toX = x; toY = y; if (!moving) step() }
                "up" -> { toX = x; toY = y; down = false; if (!moving) step() }
            }
            "wheel" -> { val far = (m.optInt("d").coerceIn(-1200, 1200) / 120f) * h * .12f; val p = Path().apply { moveTo(x, y); lineTo(x, (y + far).coerceIn(0f, h - 1f)) }; if (!down && !moving) dispatchGesture(GestureDescription.Builder().addStroke(GestureDescription.StrokeDescription(p, 0, 90)).build(), null, null) }
            "nav" -> performGlobalAction(when (m.optString("k")) { "home" -> GLOBAL_ACTION_HOME; "recents" -> GLOBAL_ACTION_RECENTS; else -> GLOBAL_ACTION_BACK })
            "type" -> write { it + m.optString("v").take(500) }
            "press" -> if (m.optString("v") == "backspace") write { it.dropLast(1) } else if (Build.VERSION.SDK_INT >= 30) field()?.performAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_IME_ENTER.id)
        }
    }
    /** Draws the finger's path piece by piece, so a drag on the laptop feels like a drag on the phone. */
    private fun step() {
        val last = !down; val path = Path().apply { moveTo(atX, atY); if (toX != atX || toY != atY) lineTo(toX, toY) }
        val s = try { stroke?.continueStroke(path, 0, if (last) 12 else 18, !last) ?: GestureDescription.StrokeDescription(path, 0, 18, !last) } catch (_: IllegalArgumentException) { moving = false; stroke = null; return }
        stroke = s; atX = toX; atY = toY; moving = true
        val sent = dispatchGesture(GestureDescription.Builder().addStroke(s).build(), object : GestureResultCallback() {
            override fun onCompleted(g: GestureDescription?) { moving = false; if (last) { stroke = null; return }; step() }
            override fun onCancelled(g: GestureDescription?) { moving = false; stroke = null }
        }, main)
        if (!sent) { moving = false; stroke = null }
    }
    private fun field() = rootInActiveWindow?.findFocus(AccessibilityNodeInfo.FOCUS_INPUT)
    private fun write(change: (String) -> String) {
        val f = field() ?: return; if (!f.isEditable) return
        val now = if (Build.VERSION.SDK_INT >= 26 && f.isShowingHintText) "" else f.text?.toString().orEmpty()
        f.performAction(AccessibilityNodeInfo.ACTION_SET_TEXT, Bundle().apply { putCharSequence(AccessibilityNodeInfo.ACTION_ARGUMENT_SET_TEXT_CHARSEQUENCE, change(now)) })
    }
}
