package de.dx8.monitor

/**
 * Gemeinsamer Teil aller Bruecken (WLAN-Bruecke auf dem Pi, Bluetooth-Bruecke auf dem Pico):
 * Byte-Strom mit Anmeldung "DX8BRIDGE 1 <passwort>\n" -> "OK 1\n", danach 64-Byte-Frames wie ueber USB.
 * Steuer-Frames [0xFF, ...] gehen nur an die Bruecke (z. B. Schutzgrenze).
 * [label] erscheint in Meldungen ("WLAN-Brücke", "Bluetooth-Brücke").
 */
/**
 * WLAN-Bruecke (Raspberry Pi) in den Apps anbieten? Zurzeit ausgeblendet: nur USB und Bluetooth-Bruecke.
 * Der Code (TcpHidLink, dx8-bridge) bleibt erhalten; zum Wiedereinschalten auf true setzen.
 */
const val WIFI_BRIDGE_ENABLED = false

abstract class BridgeLink(val label: String) : HidLink {
    /** Teilweise empfangener Frame (der Strom liefert in beliebigen Stuecken). */
    private val pending = ByteArray(64)
    private var have = 0

    /** Bytes senden; Fehler als Exception. */
    protected abstract fun writeRaw(b: ByteArray, off: Int, len: Int)

    /** Bis [len] Bytes lesen: Anzahl, 0 bei Timeout, -1 wenn die Gegenseite getrennt hat. */
    protected abstract fun readRaw(b: ByteArray, off: Int, len: Int, timeoutMs: Int): Int

    /** Anmeldung; wirft [Dx8Exception] mit verstaendlicher Meldung. */
    protected fun login(token: String, timeoutMs: Int) {
        val hello = "DX8BRIDGE 1 $token\n".toByteArray(Charsets.UTF_8)
        writeRaw(hello, 0, hello.size)
        val reply = readLine(timeoutMs)
        if (!reply.startsWith("OK")) throw Dx8Exception(replyText(reply))
    }

    /** Meldung zu einer abgelehnten Anmeldung. "ERR BT <text>" kommt vom Bluetooth-Helfer unter Windows. */
    fun replyText(reply: String) = when {
        reply.startsWith("ERR belegt") -> "$label: zu viele Geräte gleichzeitig verbunden – eines trennen"
        reply.startsWith("ERR BT ") -> "$label: ${reply.removePrefix("ERR BT ")}"
        reply.startsWith("ERR") -> "$label: Anmeldung abgelehnt (Passwort?)"
        reply.isEmpty() -> "$label antwortet nicht"
        else -> "$label antwortet nicht passend"
    }

    private fun readLine(timeoutMs: Int): String {
        val sb = StringBuilder()
        val one = ByteArray(1)
        val end = System.currentTimeMillis() + timeoutMs
        while (sb.length < 200) {
            val left = (end - System.currentTimeMillis()).toInt()
            if (left <= 0) break
            val n = readRaw(one, 0, 1, left)
            if (n < 0) break
            if (n == 0) continue
            if (one[0] == '\n'.code.toByte()) break
            sb.append((one[0].toInt() and 0xFF).toChar())
        }
        return sb.toString().trim()
    }

    override fun send(frame: ByteArray) {
        try {
            writeRaw(frame, 0, 64)
        } catch (e: Dx8Exception) {
            throw e
        } catch (e: Exception) {
            throw Dx8Exception("$label: Senden fehlgeschlagen (${e.message})")
        }
    }

    override fun receive(buf: ByteArray, timeoutMs: Int): Int {
        try {
            val end = System.currentTimeMillis() + maxOf(1, timeoutMs)
            while (have < 64) {
                val left = (end - System.currentTimeMillis()).toInt()
                if (left <= 0) return 0                // Teilstueck bleibt fuer den naechsten Aufruf erhalten
                val n = readRaw(pending, have, 64 - have, left)
                if (n < 0) throw Dx8Exception("$label hat die Verbindung getrennt")
                have += n
            }
            pending.copyInto(buf, 0, 0, 64)
            have = 0
            return 64
        } catch (e: Dx8Exception) {
            throw e
        } catch (e: Exception) {
            throw Dx8Exception("$label: Empfang fehlgeschlagen (${e.message})")
        }
    }

    companion object {
        /** Steuer-Frame "Schutz setzen": [0xFF, 'G', an, mV hi, mV lo] */
        fun guardFrame(enabled: Boolean, limitV: Double): ByteArray {
            val mv = Math.round(limitV * 1000).toInt().coerceIn(0, 65535)
            return ByteArray(64).also {
                it[0] = 0xFF.toByte(); it[1] = 'G'.code.toByte(); it[2] = if (enabled) 1 else 0
                it[3] = (mv shr 8).toByte(); it[4] = mv.toByte()
            }
        }
    }
}
