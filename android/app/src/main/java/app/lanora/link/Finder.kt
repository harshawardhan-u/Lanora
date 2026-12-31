package app.lanora.link

import org.json.JSONObject
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.NetworkInterface
import java.net.SocketTimeoutException

data class Found(val id: String, val name: String, val host: String, val port: Int, val adding: Boolean)

const val PORT = 47470

/** Calls out on the home network, "any laptop with Lanora here?", and collects the answers. */
object Finder {
    fun look(ms: Int = 1200, found: (Found) -> Unit) {
        DatagramSocket().use { s ->
            s.broadcast = true; s.soTimeout = 250
            val call = "SOFA1?".toByteArray()
            val end = System.currentTimeMillis() + ms; var next = 0L
            while (System.currentTimeMillis() < end) {
                if (System.currentTimeMillis() >= next) {
                    next = System.currentTimeMillis() + 500
                    for (a in everywhere()) runCatching { s.send(DatagramPacket(call, call.size, a, 47471)) }
                }
                try {
                    val p = DatagramPacket(ByteArray(2048), 2048); s.receive(p)
                    val j = JSONObject(String(p.data, 0, p.length))
                    if (j.optString("t") == "sofa" && j.optString("id").isNotEmpty()) found(Found(j.getString("id"), j.optString("name").take(60), p.address.hostAddress!!, j.optInt("port", PORT), j.optBoolean("adding")))
                } catch (_: SocketTimeoutException) { } catch (_: org.json.JSONException) { }
            }
        }
    }
    /** Some Wi-Fi boxes swallow the call above. Then a short knock on the last known door tells whether a laptop is awake. */
    fun knock(host: String, port: Int) = runCatching { java.net.Socket().use { it.connect(java.net.InetSocketAddress(host, port), 700) } }.isSuccess
    private fun everywhere(): List<InetAddress> = buildList {
        add(InetAddress.getByName("255.255.255.255"))
        runCatching { NetworkInterface.getNetworkInterfaces().asSequence().filter { it.isUp && !it.isLoopback }.forEach { n -> n.interfaceAddresses.mapNotNullTo(this) { it.broadcast } } }
        if (android.os.Build.HARDWARE == "ranchu") add(InetAddress.getByName("10.0.2.2")) // the computer around a test phone
    }.distinct()
}
