package app.lanora.ui

import app.lanora.Cmd
import java.text.Normalizer

/** Understands short wishes like "open downloads" or "gaana chalao" without any AI: it compares words with the names of your commands. */
object Match {
    private val filler = ("a an the my me i want to please can you hey open run start play watch show get find search for on in of from and do go " +
        "karo kar do dikhao dikha chalao chala kholo khol mera meri mere mujhe ka ki ke ko se par pe lagao करो दिखाओ चलाओ खोलो मेरा मेरी मेरे मुझे का की के को से पर").split(" ").toSet()
    private val same = listOf(setOf("music", "gaana", "gana", "songs", "song", "गाना", "गाने"), setOf("film", "movie", "picture", "फिल्म", "फ़िल्म"), setOf("photo", "photos", "tasveer", "pictures", "फोटो"), setOf("bill", "bijli", "बिल"), setOf("news", "khabar", "samachar", "खबर", "समाचार"))
    private fun words(s: String) = Regex("[\\p{L}\\p{M}\\p{N}'-]+").findAll(Normalizer.normalize(s.lowercase(), Normalizer.Form.NFC)).map { it.value }.toList()
    private fun alike(a: String, b: String) = a == b || minOf(a.length, b.length) >= 4 && (a.startsWith(b) || b.startsWith(a)) || same.any { a in it && b in it }
    fun find(text: String, all: List<Cmd>): Cmd? {
        val said = words(text); if (said.isEmpty()) return null
        return all.mapNotNull { c -> val name = words(c.name); val main = name.filter { it !in filler }.ifEmpty { name }; val hits = main.count { w -> said.any { alike(it, w) } }; if (hits == 0) null else Triple(c, hits.toFloat() / main.size, hits) }.maxWithOrNull(compareBy({ it.second }, { it.third }))?.first
    }
}
