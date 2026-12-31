package app.lanora.mirror

import android.app.Activity
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.hardware.display.DisplayManager
import android.hardware.display.VirtualDisplay
import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaFormat
import android.media.projection.MediaProjection
import android.media.projection.MediaProjectionConfig
import android.media.projection.MediaProjectionManager
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.HandlerThread
import android.os.IBinder
import android.view.WindowManager
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import app.lanora.MainActivity
import app.lanora.R
import app.lanora.Lanora
import app.lanora.link.Line
import app.lanora.link.VIDEO
import org.json.JSONObject
import java.nio.ByteBuffer
import kotlin.concurrent.thread
import kotlin.math.roundToInt

/** Whatever carries out touches from the laptop. Exists only in the "tap" version of the app. */
interface Fingers { fun handle(m: JSONObject) }

/** Showing this phone on the laptop. It starts only after a yes on this phone, every single time. */
object Mirror {
    var on by mutableStateOf(false)
    var fingers by mutableStateOf<Fingers?>(null)
    val canTap get() = Lanora.app.resources.getBoolean(R.bool.can_tap)
    /** False again as soon as the laptop takes its question back, also while Android is still asking for permission. */
    var wanted = false
    /** Newer Androids offer to share only one app; the laptop needs the whole screen, so that is what is asked for. */
    fun ask(a: Activity): Intent = (a.getSystemService(Context.MEDIA_PROJECTION_SERVICE) as MediaProjectionManager).let { if (Build.VERSION.SDK_INT >= 34) it.createScreenCaptureIntent(MediaProjectionConfig.createConfigForDefaultDisplay()) else it.createScreenCaptureIntent() }
    fun allowed(result: Int, data: Intent?) {
        if (!wanted) return
        if (result != Activity.RESULT_OK || data == null) { refuse(); return }
        Lanora.app.startForegroundService(Intent(Lanora.app, MirrorService::class.java).putExtra("result", result).putExtra("data", data))
    }
    fun refuse() { Lanora.asks = null; wanted = false; Lanora.send("phone", "say" to "no") }
    fun hello() { Lanora.send("phone", "say" to if (fingers != null) "hands" else "nohands", "can" to canTap) }
    fun stop() { if (on) Lanora.app.stopService(Intent(Lanora.app, MirrorService::class.java)) }
    /** Touches from the laptop. Ignored unless this phone is being shown right now. */
    fun handle(m: JSONObject) { if (on) fingers?.handle(m) }
}

class MirrorService : Service() {
    private var projection: MediaProjection? = null; private var display: VirtualDisplay? = null; private var codec: MediaCodec? = null; @Volatile private var line: Line? = null
    private val worker = HandlerThread("lanora-mirror").apply { start() }; private val handler = Handler(worker.looper); private var header = ByteArray(0); private var skip = false; private var size = 0 to 0
    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == "stop" || intent == null) { stopSelf(); return START_NOT_STICKY }
        val notes = getSystemService(NotificationManager::class.java)
        notes.createNotificationChannel(NotificationChannel("mirror", "Showing this phone", NotificationManager.IMPORTANCE_LOW))
        val open = PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)
        val end = PendingIntent.getService(this, 1, Intent(this, MirrorService::class.java).setAction("stop"), PendingIntent.FLAG_IMMUTABLE)
        val note = Notification.Builder(this, "mirror").setSmallIcon(R.drawable.small).setContentTitle("Your laptop can see this phone").setContentText(Lanora.laptop?.name).setContentIntent(open).setOngoing(true).addAction(Notification.Action.Builder(null, "Stop", end).build()).build()
        if (Build.VERSION.SDK_INT >= 29) startForeground(7, note, ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION) else startForeground(7, note)
        @Suppress("DEPRECATION") val data = intent.getParcelableExtra<Intent>("data")!!
        val p = (getSystemService(Context.MEDIA_PROJECTION_SERVICE) as MediaProjectionManager).getMediaProjection(intent.getIntExtra("result", 0), data) ?: run { stopSelf(); return START_NOT_STICKY }
        projection = p; Mirror.on = true; Lanora.asks = null
        p.registerCallback(object : MediaProjection.Callback() { override fun onStop() { stopSelf() }; override fun onCapturedContentResize(w: Int, h: Int) { handler.post { restart(w, h) } } }, handler)
        val l = Lanora.laptop
        if (l == null) { stopSelf(); return START_NOT_STICKY }
        thread(name = "lanora-mirror-line", isDaemon = true) {
            try { val c = Line.open(l.host, l.port, l.pin); line = c; c.send("hello", "id" to Lanora.memory.me, "token" to l.token, "role" to "mirror"); Lanora.main.post { Mirror.hello() }; val (w, h) = real(); handler.post { restart(w, h) }; while (true) c.read() } catch (_: Exception) { }
            Lanora.main.post { stopSelf() }
        }
        return START_NOT_STICKY
    }
    private fun real(): Pair<Int, Int> { val w = getSystemService(WindowManager::class.java); return if (Build.VERSION.SDK_INT >= 30) w.maximumWindowMetrics.bounds.let { it.width() to it.height() } else android.graphics.Point().also { @Suppress("DEPRECATION") w.defaultDisplay.getRealSize(it) }.let { it.x to it.y } }

    private fun restart(fullW: Int, fullH: Int) {
        val c = line ?: return; val p = projection ?: return
        val m = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_VIDEO_AVC)
        // Exactly the phone's shape where the video chip allows it, so touches from the laptop land where they should.
        val can = m.codecInfo.getCapabilitiesForType(MediaFormat.MIMETYPE_VIDEO_AVC).videoCapabilities!!
        fun fit(v: Float, step: Int) = (v / step).roundToInt() * step
        val scale = minOf(1f, 1440f / maxOf(fullW, fullH)); var w = fit(fullW * scale, maxOf(2, can.widthAlignment)); var h = fit(fullH * scale, maxOf(2, can.heightAlignment))
        if (!can.isSizeSupported(w, h)) { w = fit(fullW * scale, 16); h = fit(fullH * scale, 16) }
        if (w < 32 || h < 32 || size == w to h) { m.release(); return }
        size = w to h; codec?.let { runCatching { it.stop() }; it.release() }
        val f = MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC, w, h).apply {
            setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface); setInteger(MediaFormat.KEY_BIT_RATE, 8_000_000); setInteger(MediaFormat.KEY_FRAME_RATE, 60); setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 10)
            setLong(MediaFormat.KEY_REPEAT_PREVIOUS_FRAME_AFTER, 100_000); setInteger(MediaFormat.KEY_PRIORITY, 0); setInteger(MediaFormat.KEY_MAX_B_FRAMES, 0); if (Build.VERSION.SDK_INT >= 30) setInteger(MediaFormat.KEY_LOW_LATENCY, 1)
        }
        header = ByteArray(0); skip = false
        m.setCallback(object : MediaCodec.Callback() {
            override fun onInputBufferAvailable(codec: MediaCodec, index: Int) { }
            override fun onOutputBufferAvailable(codec: MediaCodec, index: Int, info: MediaCodec.BufferInfo) {
                try {
                    val b = codec.getOutputBuffer(index)!!; b.position(info.offset); b.limit(info.offset + info.size); val d = ByteArray(info.size); b.get(d); codec.releaseOutputBuffer(index, false)
                    if (info.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG != 0) { header = d; return }
                    val key = info.flags and MediaCodec.BUFFER_FLAG_KEY_FRAME != 0
                    // When the Wi-Fi is behind, leave pictures out and continue with a fresh, complete one.
                    if (c.waiting > 8 && !key) { if (!skip) { skip = true; codec.setParameters(Bundle().apply { putInt(MediaCodec.PARAMETER_KEY_REQUEST_SYNC_FRAME, 0) }) }; return }
                    if (skip && !key) return
                    skip = false
                    val head = ByteBuffer.allocate(9).put(if (key) 1 else 0).putLong(info.presentationTimeUs).array()
                    if (key) c.put(VIDEO, head, header, d) else c.put(VIDEO, head, d)
                } catch (_: IllegalStateException) { }
            }
            override fun onError(codec: MediaCodec, e: MediaCodec.CodecException) { Lanora.main.post { stopSelf() } }
            override fun onOutputFormatChanged(codec: MediaCodec, format: MediaFormat) { }
        }, handler)
        m.configure(f, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE); val surface = m.createInputSurface(); m.start(); codec = m
        val dpi = resources.configuration.densityDpi
        display?.apply { resize(w, h, dpi); this.surface = surface } ?: run { display = p.createVirtualDisplay("Lanora", w, h, dpi, DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR, surface, null, handler) }
    }
    override fun onConfigurationChanged(c: android.content.res.Configuration) { super.onConfigurationChanged(c); val (w, h) = real(); handler.post { if (codec != null) restart(w, h) } }
    override fun onDestroy() {
        Mirror.on = false; line?.close(); runCatching { projection?.stop() }
        handler.post { display?.release(); codec?.let { runCatching { it.stop() }; it.release() }; codec = null; worker.quitSafely() }
        Lanora.send("phone", "say" to "off"); if (!Lanora.visible) Lanora.sleep(); super.onDestroy()
    }
}
