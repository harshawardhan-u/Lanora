package app.lanora.link

import org.json.JSONObject
import java.io.BufferedInputStream
import java.io.DataInputStream
import java.net.InetSocketAddress
import java.net.Socket
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import java.util.concurrent.LinkedBlockingDeque
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLSocket
import javax.net.ssl.X509TrustManager
import kotlin.concurrent.thread

const val TEXT = 1
const val VIDEO = 2
const val SOUND = 3

class Packet(val type: Int, val data: ByteArray)
class WrongLaptop : CertificateException("This is not the laptop that was paired.")

fun sha(vararg parts: ByteArray): ByteArray = MessageDigest.getInstance("SHA-256").run { parts.forEach(::update); digest() }
fun ByteArray.hex() = joinToString("") { "%02x".format(it) }
fun String.unhex() = chunked(2).map { it.toInt(16).toByte() }.toByteArray()
fun random(n: Int) = ByteArray(n).also { SecureRandom().nextBytes(it) }

/** One encrypted connection to the laptop. It only talks to the laptop whose fingerprint it knows. */
class Line private constructor(private val socket: SSLSocket, val fingerprint: String) {
    private val input = DataInputStream(BufferedInputStream(socket.inputStream, 1 shl 16))
    private val queue = LinkedBlockingDeque<ByteArray>()
    @Volatile var closed = false; private set
    /** How much is still waiting to be sent. Used when this phone shows its own screen. */
    val waiting get() = queue.size

    init {
        thread(name = "lanora-send", isDaemon = true) {
            try { val out = socket.outputStream; while (!closed) { val p = queue.take(); if (p.isEmpty()) break; out.write(p); out.flush() } } catch (_: Exception) { }
            close()
        }
    }

    fun send(message: JSONObject) = put(TEXT, message.toString().toByteArray())
    fun send(type: String, vararg fields: Pair<String, Any?>) = send(JSONObject().put("t", type).apply { fields.forEach { (k, v) -> put(k, v) } })
    fun put(type: Int, vararg parts: ByteArray) {
        if (closed) return
        val size = parts.sumOf { it.size }; val p = ByteArray(5 + size)
        for (i in 0..3) p[i] = (size shr (24 - 8 * i)).toByte()
        p[4] = type.toByte(); var at = 5
        for (b in parts) { b.copyInto(p, at); at += b.size }
        queue.put(p)
    }

    /** Waits for the next message. Throws when the line is gone. */
    fun read(): Packet {
        val size = input.readInt(); val type = input.readUnsignedByte()
        require(size in 0..(16 shl 20)) { "bad size" }
        return Packet(type, ByteArray(size).also(input::readFully))
    }
    fun readText(): JSONObject { while (true) { val p = read(); if (p.type == TEXT) return JSONObject(String(p.data)) } }
    fun timeout(ms: Int) { socket.soTimeout = ms }

    fun close() {
        if (closed) return
        closed = true
        queue.clear(); queue.put(ByteArray(0))
        thread(isDaemon = true) { runCatching { socket.close() } }
    }

    companion object {
        /** [pin] is the fingerprint remembered from pairing. Null only while pairing, when both people compare a number instead. */
        fun open(host: String, port: Int, pin: String?): Line {
            var seen = ""
            val trust = object : X509TrustManager {
                override fun checkClientTrusted(chain: Array<X509Certificate>, type: String) = throw CertificateException()
                override fun checkServerTrusted(chain: Array<X509Certificate>, type: String) {
                    seen = sha(chain[0].encoded).hex()
                    if (pin != null && !MessageDigest.isEqual(pin.toByteArray(), seen.toByteArray())) throw WrongLaptop()
                }
                override fun getAcceptedIssuers() = emptyArray<X509Certificate>()
            }
            val raw = Socket()
            try {
                raw.tcpNoDelay = true
                raw.connect(InetSocketAddress(host, port), 2500)
                raw.soTimeout = 8000
                val tls = SSLContext.getInstance("TLSv1.2").apply { init(null, arrayOf(trust), SecureRandom()) }
                val s = tls.socketFactory.createSocket(raw, host, port, true) as SSLSocket
                s.startHandshake()
                raw.soTimeout = 0
                check(seen.isNotEmpty())
                return Line(s, seen)
            } catch (e: Exception) { runCatching { raw.close() }; throw e }
        }
    }
}
