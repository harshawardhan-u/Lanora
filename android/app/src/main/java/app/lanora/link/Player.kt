package app.lanora.link

import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioTrack
import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaCodecList
import android.media.MediaFormat
import android.os.Build
import android.os.Handler
import android.os.HandlerThread
import android.view.Surface
import java.nio.ByteBuffer
import java.util.ArrayDeque

/**
 * Turns the laptop's video into pictures with the phone's own video chip, as soon as each one arrives.
 * Chips differ. When one does not work, the next [attempt] asks less of it, and the third one works without the chip.
 */
class Player(private val surface: Surface, private val width: Int, private val height: Int, private val attempt: Int, private val shown: (Long) -> Unit, private val broken: (String) -> Unit) {
    private class Piece(val data: ByteArray, val offset: Int, val time: Long, val key: Boolean)
    private val thread = HandlerThread("lanora-video").apply { start() }
    private val handler = Handler(thread.looper)
    private var codec: MediaCodec? = null
    private val waiting = ArrayDeque<Piece>(); private val free = ArrayDeque<Int>()
    private var closed = false

    fun push(data: ByteArray, offset: Int, time: Long, key: Boolean) { handler.post { if (!closed) { if (codec == null) { if (!key) return@post; start(data, offset) }; waiting.add(Piece(data, offset, time, key)); feed(); if (stuck()) fail("the chip hung itself up") } } }

    // A chip that takes pictures but shows none for a while has hung itself up. A new one takes over.
    private var fed = 0; private var since = 0L
    private fun stuck(): Boolean { return codec != null && fed + waiting.size > 12 && fed > 0 && System.nanoTime() - since > 1_500_000_000L }

    private var name = "?"; private var any = false
    private fun fail(why: String) { stop(); broken("way ${attempt + 1}, $name, ${width}x$height: $why") }
    // Not one picture came out: it never will.
    private val first = object : Runnable { var again = false; override fun run() { if (closed || codec == null || any) return; if (fed >= 8 || again) fail("$fed pictures went in, none came out") else { again = true; handler.postDelayed(this, 3000) } } }
    private fun plain() = MediaCodecList(MediaCodecList.REGULAR_CODECS).codecInfos.firstOrNull { i -> !i.isEncoder && i.supportedTypes.any { it.equals(MediaFormat.MIMETYPE_VIDEO_AVC, true) } && (if (Build.VERSION.SDK_INT >= 29) i.isSoftwareOnly else i.name.startsWith("OMX.google.")) }?.name

    private fun start(first: ByteArray, offset: Int) {
        val format = MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC, width, height)
        // The first picture carries a short description of the video, which some chips want before they start.
        // It has to be a copy: Android reads such a buffer from the start of its array, even when the buffer begins further in.
        pieces(first, offset).forEach { (from, to) -> when (first[from + 4].toInt() and 31) { 7 -> format.setByteBuffer("csd-0", ByteBuffer.wrap(first.copyOfRange(from, to))); 8 -> format.setByteBuffer("csd-1", ByteBuffer.wrap(first.copyOfRange(from, to))) } }
        if (attempt == 0) format.setInteger(MediaFormat.KEY_PRIORITY, 0)
        format.setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, 2 shl 20)
        val c = try { (if (attempt == 2) plain()?.let { MediaCodec.createByCodecName(it) } else null) ?: MediaCodec.createDecoderByType(MediaFormat.MIMETYPE_VIDEO_AVC) } catch (e: Exception) { fail("$e"); return }
        name = c.name
        if (attempt == 0 && Build.VERSION.SDK_INT >= 30 && runCatching { c.codecInfo.getCapabilitiesForType(MediaFormat.MIMETYPE_VIDEO_AVC).isFeatureSupported(MediaCodecInfo.CodecCapabilities.FEATURE_LowLatency) }.getOrDefault(false)) format.setInteger(MediaFormat.KEY_LOW_LATENCY, 1)
        c.setCallback(object : MediaCodec.Callback() {
            override fun onInputBufferAvailable(m: MediaCodec, index: Int) { free.add(index); feed() }
            override fun onOutputBufferAvailable(m: MediaCodec, index: Int, info: MediaCodec.BufferInfo) { runCatching { m.releaseOutputBuffer(index, info.size > 0) }; fed = 0; any = true; shown(info.presentationTimeUs) }
            override fun onError(m: MediaCodec, e: MediaCodec.CodecException) { if (!closed && m === codec) fail("${e.diagnosticInfo} ${e.message ?: ""}") }
            override fun onOutputFormatChanged(m: MediaCodec, f: MediaFormat) { }
        }, handler)
        try { c.configure(format, surface, null, 0); c.start(); codec = c; fed = 0; handler.postDelayed(this.first, 3000) } catch (e: Exception) { runCatching { c.release() }; fail("$e") }
    }
    private fun feed() {
        val c = codec ?: return
        while (free.isNotEmpty() && waiting.isNotEmpty()) {
            val p = waiting.poll()!!; val i = free.poll()!!
            try { val b = c.getInputBuffer(i)!!; b.clear(); val n = p.data.size - p.offset; if (n > b.capacity()) { fail("a picture of $n does not fit into ${b.capacity()}"); return }; b.put(p.data, p.offset, n); c.queueInputBuffer(i, 0, n, p.time, if (p.key) MediaCodec.BUFFER_FLAG_KEY_FRAME else 0); if (fed++ == 0) since = System.nanoTime() } catch (e: IllegalStateException) { fail("$e"); return }
        }
    }
    private fun stop() { codec?.let { runCatching { it.stop() }; runCatching { it.release() } }; codec = null; free.clear(); waiting.clear() }
    fun close() { handler.post { closed = true; stop(); thread.quitSafely() } }

    companion object {
        /** Finds the parts of a picture: each one starts with 0 0 0 1 or 0 0 1. */
        fun pieces(d: ByteArray, offset: Int): List<Pair<Int, Int>> {
            val at = ArrayList<Int>(); var i = offset; val end = minOf(d.size, offset + 512)
            while (i + 3 < end) { if (d[i].toInt() == 0 && d[i + 1].toInt() == 0) { if (d[i + 2].toInt() == 0 && d[i + 3].toInt() == 1) { at.add(i); i += 4; continue }; if (d[i + 2].toInt() == 1) { at.add(i - 1); i += 3; continue } }; i++ }
            return at.filter { it >= offset }.mapIndexed { k, from -> from to (at.filter { it >= offset }.getOrNull(k + 1) ?: d.size) }
        }
    }
}

/** Plays what the laptop is playing. Skips ahead when it falls behind, so sound and picture stay together. */
class Speaker {
    private val track = AudioTrack.Builder()
        .setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_MOVIE).build())
        .setAudioFormat(AudioFormat.Builder().setSampleRate(48000).setEncoding(AudioFormat.ENCODING_PCM_16BIT).setChannelMask(AudioFormat.CHANNEL_OUT_STEREO).build())
        .setBufferSizeInBytes(maxOf(AudioTrack.getMinBufferSize(48000, AudioFormat.CHANNEL_OUT_STEREO, AudioFormat.ENCODING_PCM_16BIT), 48000 * 4 / 8)) // an eighth of a second
        .setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY).build().apply { play() }
    fun play(data: ByteArray) { runCatching { track.write(data, 0, data.size, AudioTrack.WRITE_NON_BLOCKING) } }
    fun close() { runCatching { track.pause(); track.flush(); track.release() } }
}
