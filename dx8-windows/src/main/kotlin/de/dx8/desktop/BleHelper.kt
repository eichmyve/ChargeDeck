package de.dx8.desktop

import de.dx8.monitor.Dx8Exception
import de.dx8.monitor.TcpHidLink
import java.io.File
import java.util.concurrent.TimeUnit

/**
 * Bluetooth-Bruecke (Pico 2 W) unter Windows: Java kommt nicht direkt an Bluetooth LE, deshalb startet die App
 * den kleinen Helfer ChargeDeckBle.exe (C#, nutzt die Windows-Bluetooth-Schnittstelle). Er meldet "PORT <n>" und
 * reicht eine TCP-Verbindung auf 127.0.0.1 an den Pico durch; darueber laeuft das Protokoll der WLAN-Bruecke.
 */
object BleHelper {
    private const val EXE = "ChargeDeckBle.exe"

    /** Helfer aus den Programmdateien in den Benutzerordner kopieren (nur wenn neu oder geaendert). */
    private fun exe(): File {
        val res = BleHelper::class.java.getResourceAsStream("/$EXE")?.use { it.readBytes() }
            ?: throw Dx8Exception("Bluetooth-Brücke: Helfer fehlt in dieser Version")
        val dir = File(System.getenv("LOCALAPPDATA") ?: System.getProperty("java.io.tmpdir"), "ChargeDeck")
        dir.mkdirs()
        val f = File(dir, EXE)
        if (!f.exists() || !f.readBytes().contentEquals(res)) f.writeBytes(res)
        return f
    }

    /** Helfer starten, Pico suchen und anmelden; blockiert bis zu ~30 s. */
    fun open(token: String): TcpHidLink {
        val p = try {
            ProcessBuilder(exe().absolutePath).redirectError(ProcessBuilder.Redirect.DISCARD).start()
        } catch (e: Dx8Exception) {
            throw e
        } catch (e: Exception) {
            throw Dx8Exception("Bluetooth-Brücke: Helfer startet nicht (${e.message})")
        }
        try {
            val line = p.inputStream.bufferedReader().readLine() ?: ""
            val port = line.removePrefix("PORT ").trim().toIntOrNull()
                ?: throw Dx8Exception("Bluetooth-Brücke: Helfer antwortet nicht")
            return TcpHidLink("127.0.0.1", port, token, connectTimeoutMs = 4000, label = "Bluetooth-Brücke",
                loginTimeoutMs = 30000, onClose = { stop(p) })
        } catch (e: Exception) {
            stop(p)
            throw if (e is Dx8Exception) e else Dx8Exception("Bluetooth-Brücke: ${e.message}")
        }
    }

    private fun stop(p: Process) {
        if (!p.waitFor(1, TimeUnit.SECONDS)) p.destroy()
    }
}
