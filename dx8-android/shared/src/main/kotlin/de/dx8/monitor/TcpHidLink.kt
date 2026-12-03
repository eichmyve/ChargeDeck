package de.dx8.monitor

import java.io.InputStream
import java.io.OutputStream
import java.net.InetSocketAddress
import java.net.Socket
import java.net.SocketTimeoutException

/**
 * Verbindung zum DX8 ueber TCP: WLAN-Bruecke (Raspberry Pi, dx8bridge.py) oder unter Windows der lokale
 * Bluetooth-Helfer (ChargeDeckBle.exe, [label] "Bluetooth-Brücke"). Protokoll siehe [BridgeLink].
 */
class TcpHidLink(
    val host: String,
    val port: Int,
    token: String,
    connectTimeoutMs: Int = 4000,
    label: String = "WLAN-Brücke",
    /** Wartezeit auf die Anmeldeantwort (Bluetooth-Helfer sucht erst das Geraet). */
    loginTimeoutMs: Int = connectTimeoutMs,
    /** Zusaetzlich beim Schliessen (z. B. Bluetooth-Helfer beenden). */
    private val onClose: (() -> Unit)? = null
) : BridgeLink(label) {
    private val socket = Socket()
    private val input: InputStream
    private val output: OutputStream

    init {
        try {
            socket.tcpNoDelay = true
            socket.connect(InetSocketAddress(host, port), connectTimeoutMs)
            input = socket.getInputStream()
            output = socket.getOutputStream()
            login(token, loginTimeoutMs)
        } catch (e: Dx8Exception) {
            close(); throw e
        } catch (e: Exception) {
            close(); throw Dx8Exception("$label $host:$port nicht erreichbar (${e.message})")
        }
    }

    override fun writeRaw(b: ByteArray, off: Int, len: Int) {
        output.write(b, off, len); output.flush()
    }

    override fun readRaw(b: ByteArray, off: Int, len: Int, timeoutMs: Int): Int {
        socket.soTimeout = maxOf(1, timeoutMs)
        return try {
            input.read(b, off, len)
        } catch (_: SocketTimeoutException) {
            0
        }
    }

    override fun close() {
        try { socket.close() } catch (_: Exception) { }
        try { onClose?.invoke() } catch (_: Exception) { }
    }

    companion object {
        const val DEFAULT_PORT = 5751
        fun guardFrame(enabled: Boolean, limitV: Double) = BridgeLink.guardFrame(enabled, limitV)
    }
}
