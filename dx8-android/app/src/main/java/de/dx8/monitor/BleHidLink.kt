package de.dx8.monitor

import android.annotation.SuppressLint
import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothGatt
import android.bluetooth.BluetoothGattCallback
import android.bluetooth.BluetoothGattCharacteristic
import android.bluetooth.BluetoothGattDescriptor
import android.bluetooth.BluetoothManager
import android.bluetooth.BluetoothProfile
import android.bluetooth.le.ScanCallback
import android.bluetooth.le.ScanFilter
import android.bluetooth.le.ScanResult
import android.bluetooth.le.ScanSettings
import android.content.Context
import android.os.Build
import java.util.UUID
import java.util.concurrent.CountDownLatch
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit

/**
 * Verbindung zum DX8 ueber die Bluetooth-Bruecke (Raspberry Pi Pico 2 W, Firmware dx8-pico):
 * Nordic-UART-Dienst, darueber derselbe Byte-Strom wie bei der WLAN-Bruecke ([BridgeLink]).
 * Oeffnen mit [open] im Hintergrund-Thread (blockiert bis verbunden und angemeldet).
 */
@SuppressLint("MissingPermission")   // Berechtigungen prueft MainActivity vor dem Verbinden
class BleHidLink private constructor(private val ctx: Context) : BridgeLink("Bluetooth-Brücke") {
    private var gatt: BluetoothGatt? = null
    private var rx: BluetoothGattCharacteristic? = null
    @Volatile private var mtu = 23
    @Volatile private var closed = false
    private val incoming = LinkedBlockingQueue<ByteArray>()
    private var cur: ByteArray? = null
    private var curPos = 0
    private var stepLatch = CountDownLatch(1)
    @Volatile private var stepOk = false
    /** Adresse des gefundenen Picos (fuer die Anzeige). */
    var address = ""; private set

    private val cb = object : BluetoothGattCallback() {
        override fun onConnectionStateChange(g: BluetoothGatt, status: Int, newState: Int) {
            if (newState == BluetoothProfile.STATE_CONNECTED && status == BluetoothGatt.GATT_SUCCESS) step(true)
            else { closed = true; step(false); incoming.offer(ByteArray(0)) }
        }
        override fun onMtuChanged(g: BluetoothGatt, m: Int, status: Int) {
            if (status == BluetoothGatt.GATT_SUCCESS) mtu = m
            step(true)
        }
        override fun onServicesDiscovered(g: BluetoothGatt, status: Int) = step(status == BluetoothGatt.GATT_SUCCESS)
        override fun onDescriptorWrite(g: BluetoothGatt, d: BluetoothGattDescriptor, status: Int) =
            step(status == BluetoothGatt.GATT_SUCCESS)
        override fun onCharacteristicWrite(g: BluetoothGatt, c: BluetoothGattCharacteristic, status: Int) =
            step(status == BluetoothGatt.GATT_SUCCESS)
        @Deprecated("bis Android 12")
        override fun onCharacteristicChanged(g: BluetoothGatt, c: BluetoothGattCharacteristic) {
            if (Build.VERSION.SDK_INT < 33 && c.uuid == TX) @Suppress("DEPRECATION") c.value?.let { incoming.offer(it.copyOf()) }
        }
        override fun onCharacteristicChanged(g: BluetoothGatt, c: BluetoothGattCharacteristic, value: ByteArray) {
            if (c.uuid == TX) incoming.offer(value.copyOf())
        }
    }

    private fun step(ok: Boolean) { stepOk = ok; stepLatch.countDown() }

    /** Einen GATT-Schritt anstossen und auf seinen Rueckruf warten. */
    private fun await(what: String, timeoutMs: Long = 5000, start: () -> Boolean) {
        stepLatch = CountDownLatch(1); stepOk = false
        if (!start()) throw Dx8Exception("$label: $what nicht möglich")
        if (!stepLatch.await(timeoutMs, TimeUnit.MILLISECONDS)) throw Dx8Exception("$label: $what – keine Antwort")
        if (!stepOk || closed) throw Dx8Exception("$label: $what fehlgeschlagen")
    }

    private fun connect(dev: BluetoothDevice, token: String) {
        address = dev.address
        await("Verbinden", 10000) {
            gatt = dev.connectGatt(ctx, false, cb, BluetoothDevice.TRANSPORT_LE); gatt != null
        }
        val g = gatt!!
        await("MTU") { g.requestMtu(247) }
        await("Dienste lesen") { g.discoverServices() }
        val svc = g.getService(SERVICE) ?: throw Dx8Exception("$label: Gerät ist keine ChargeDeck-Brücke")
        rx = svc.getCharacteristic(RX)
        val tx = svc.getCharacteristic(TX)
        if (rx == null || tx == null) throw Dx8Exception("$label: UART-Dienst unvollständig")
        g.setCharacteristicNotification(tx, true)
        val cccd = tx.getDescriptor(CCCD) ?: throw Dx8Exception("$label: Benachrichtigung nicht verfügbar")
        await("Benachrichtigung einschalten") {
            if (Build.VERSION.SDK_INT >= 33)
                g.writeDescriptor(cccd, BluetoothGattDescriptor.ENABLE_NOTIFICATION_VALUE) == BluetoothGatt.GATT_SUCCESS
            else @Suppress("DEPRECATION") run {
                cccd.value = BluetoothGattDescriptor.ENABLE_NOTIFICATION_VALUE; g.writeDescriptor(cccd)
            }
        }
        login(token, 4000)
    }

    override fun writeRaw(b: ByteArray, off: Int, len: Int) {
        val g = gatt ?: throw Dx8Exception("$label: nicht verbunden")
        val c = rx ?: throw Dx8Exception("$label: nicht verbunden")
        if (closed) throw Dx8Exception("$label hat die Verbindung getrennt")
        val chunk = maxOf(20, mtu - 3)
        var p = off
        while (p < off + len) {
            val part = b.copyOfRange(p, minOf(off + len, p + chunk))
            await("Senden", 3000) {
                if (Build.VERSION.SDK_INT >= 33)
                    g.writeCharacteristic(c, part, BluetoothGattCharacteristic.WRITE_TYPE_DEFAULT) == BluetoothGatt.GATT_SUCCESS
                else @Suppress("DEPRECATION") run {
                    c.writeType = BluetoothGattCharacteristic.WRITE_TYPE_DEFAULT; c.value = part; g.writeCharacteristic(c)
                }
            }
            p += part.size
        }
    }

    override fun readRaw(b: ByteArray, off: Int, len: Int, timeoutMs: Int): Int {
        var c = cur
        if (c == null || curPos >= c.size) {
            if (closed && incoming.isEmpty()) return -1
            c = incoming.poll(maxOf(1, timeoutMs).toLong(), TimeUnit.MILLISECONDS) ?: return 0
            if (c.isEmpty()) return -1                 // Verbindung getrennt
            cur = c; curPos = 0
        }
        val n = minOf(len, c.size - curPos)
        System.arraycopy(c, curPos, b, off, n)
        curPos += n
        return n
    }

    override fun close() {
        closed = true
        try { gatt?.disconnect() } catch (_: Exception) { }
        try { gatt?.close() } catch (_: Exception) { }
        gatt = null
    }

    companion object {
        /** Nordic-UART-Dienst (wie RCD Link). RX = App schreibt, TX = Bruecke benachrichtigt. */
        val SERVICE: UUID = UUID.fromString("6e400001-b5a3-f393-e0a9-e50e24dcca9e")
        val RX: UUID = UUID.fromString("6e400002-b5a3-f393-e0a9-e50e24dcca9e")
        val TX: UUID = UUID.fromString("6e400003-b5a3-f393-e0a9-e50e24dcca9e")
        val CCCD: UUID = UUID.fromString("00002902-0000-1000-8000-00805f9b34fb")
        const val NAME = "ChargeDeck-DX8"

        /** Bluetooth-Berechtigungen, die vor dem Verbinden erteilt sein muessen. */
        val permissions: Array<String> get() =
            if (Build.VERSION.SDK_INT >= 31) arrayOf(android.Manifest.permission.BLUETOOTH_SCAN, android.Manifest.permission.BLUETOOTH_CONNECT)
            else arrayOf(android.Manifest.permission.ACCESS_FINE_LOCATION)

        /** Pico suchen (Name "ChargeDeck-DX8"), verbinden, anmelden. Blockiert bis zu ~20 s. */
        fun open(ctx: Context, token: String, scanMs: Long = 8000): BleHidLink {
            val bm = ctx.getSystemService(Context.BLUETOOTH_SERVICE) as? BluetoothManager
            val adapter = bm?.adapter ?: throw Dx8Exception("Bluetooth-Brücke: dieses Gerät hat kein Bluetooth")
            if (!adapter.isEnabled) throw Dx8Exception("Bluetooth-Brücke: Bluetooth ist ausgeschaltet")
            val scanner = adapter.bluetoothLeScanner ?: throw Dx8Exception("Bluetooth-Brücke: Bluetooth ist ausgeschaltet")
            val found = CountDownLatch(1)
            var dev: BluetoothDevice? = null
            var scanErr = 0
            val scb = object : ScanCallback() {
                override fun onScanResult(type: Int, r: ScanResult) {
                    // nur ueber den Namen: andere Geraete (z. B. Jeti-Dienst auf dem Pi) nutzen denselben UART-Dienst
                    if (dev == null && (r.scanRecord?.deviceName == NAME || r.device.name == NAME)) {
                        dev = r.device; found.countDown()
                    }
                }
                override fun onScanFailed(errorCode: Int) { scanErr = errorCode; found.countDown() }
            }
            val settings = ScanSettings.Builder().setScanMode(ScanSettings.SCAN_MODE_LOW_LATENCY).build()
            // ohne Filter suchen (manche Geraete liefern die UUID erst in der Scan-Antwort); Auswahl im Rueckruf
            scanner.startScan(emptyList<ScanFilter>(), settings, scb)
            try { found.await(scanMs, TimeUnit.MILLISECONDS) } finally { try { scanner.stopScan(scb) } catch (_: Exception) { } }
            if (scanErr != 0) throw Dx8Exception("Bluetooth-Brücke: Suche fehlgeschlagen (Code $scanErr)")
            val d = dev ?: throw Dx8Exception("Bluetooth-Brücke: kein $NAME gefunden – Pico eingeschaltet und in der Nähe?")
            val link = BleHidLink(ctx.applicationContext)
            try { link.connect(d, token) } catch (e: Exception) { link.close(); throw e }
            return link
        }
    }
}
