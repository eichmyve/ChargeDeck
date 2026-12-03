// ChargeDeck Bluetooth-Helfer fuer Windows: verbindet die Windows-App (TCP auf 127.0.0.1) mit der
// Bluetooth-Bruecke "ChargeDeck-DX8" (Pico 2 W, Nordic-UART-Dienst). Reicht die Bytes in beide Richtungen
// unveraendert weiter; Anmeldung und Frames macht die App (Protokoll wie die WLAN-Bruecke).
//
// Aufruf: ChargeDeckBle.exe            -> schreibt "PORT <n>" auf stdout, wartet auf genau eine Verbindung
// Kann der Pico nicht verbunden werden, bekommt die App "ERR BT <grund>\n" und die Verbindung wird getrennt.
// Gebaut mit dem C#-Compiler von .NET Framework 4.x (in Windows enthalten), siehe build.gradle.kts.
using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Foundation;
using Windows.Storage.Streams;

class ChargeDeckBle {
    static readonly Guid Service = new Guid("6e400001-b5a3-f393-e0a9-e50e24dcca9e");
    static readonly Guid RxUuid = new Guid("6e400002-b5a3-f393-e0a9-e50e24dcca9e");
    static readonly Guid TxUuid = new Guid("6e400003-b5a3-f393-e0a9-e50e24dcca9e");
    const string Name = "ChargeDeck-DX8";

    static NetworkStream net;
    static readonly object netLock = new object();
    static volatile bool done;

    /** WinRT-Vorgang abwarten (ohne die Erweiterungen aus System.Runtime.WindowsRuntime). */
    static Task<T> W<T>(IAsyncOperation<T> op) {
        var t = new TaskCompletionSource<T>();
        op.Completed = (i, s) => {
            if (s == AsyncStatus.Completed) t.TrySetResult(i.GetResults());
            else t.TrySetException(new Exception(s == AsyncStatus.Error ? i.ErrorCode.Message : s.ToString()));
        };
        return t.Task;
    }

    static int Main() {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        Console.WriteLine("PORT " + ((IPEndPoint)listener.LocalEndpoint).Port);
        Console.Out.Flush();
        var acc = listener.AcceptTcpClientAsync();
        if (!acc.Wait(30000)) return 2;                  // App hat sich nicht gemeldet
        var client = acc.Result;
        listener.Stop();
        client.NoDelay = true;
        net = client.GetStream();
        try {
            Run().Wait();
        } catch (AggregateException e) {
            Fail(e.InnerException != null ? e.InnerException.Message : e.Message);
        } catch (Exception e) {
            Fail(e.Message);
        }
        try { client.Close(); } catch { }
        return 0;
    }

    static void Fail(string msg) {
        if (done) return;
        done = true;
        Console.Error.WriteLine(msg);
        try {
            var b = Encoding.UTF8.GetBytes("ERR BT " + msg.Replace("\r", " ").Replace("\n", " ") + "\n");
            lock (netLock) net.Write(b, 0, b.Length);
        } catch { }
    }

    static async Task<ulong> Scan() {
        var found = new TaskCompletionSource<ulong>();
        var w = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
        w.Received += (s, e) => {
            // nur ueber den Namen: andere Geraete (z. B. Jeti-Dienst auf dem Pi) nutzen denselben UART-Dienst
            if (e.Advertisement.LocalName == Name) found.TrySetResult(e.BluetoothAddress);
        };
        w.Start();
        var first = await Task.WhenAny(found.Task, Task.Delay(8000));
        w.Stop();
        if (first != found.Task) {
            if (w.Status == BluetoothLEAdvertisementWatcherStatus.Aborted)
                throw new Exception("Bluetooth ist ausgeschaltet oder nicht vorhanden");
            throw new Exception("kein " + Name + " gefunden – Pico eingeschaltet und in der Nähe?");
        }
        return found.Task.Result;
    }

    static async Task Run() {
        ulong addr = await Scan();
        var dev = await W(BluetoothLEDevice.FromBluetoothAddressAsync(addr));
        if (dev == null) throw new Exception("Verbinden nicht möglich");
        var sr = await W(dev.GetGattServicesForUuidAsync(Service, BluetoothCacheMode.Uncached));
        if (sr.Status != GattCommunicationStatus.Success || sr.Services.Count == 0)
            throw new Exception("Gerät ist keine ChargeDeck-Brücke (" + sr.Status + ")");
        var svc = sr.Services[0];
        var rxr = await W(svc.GetCharacteristicsForUuidAsync(RxUuid, BluetoothCacheMode.Uncached));
        var txr = await W(svc.GetCharacteristicsForUuidAsync(TxUuid, BluetoothCacheMode.Uncached));
        if (rxr.Characteristics.Count == 0 || txr.Characteristics.Count == 0) throw new Exception("UART-Dienst unvollständig");
        var rx = rxr.Characteristics[0];
        var tx = txr.Characteristics[0];
        int chunk = 20;
        try {
            var sess = await W(GattSession.FromDeviceIdAsync(dev.BluetoothDeviceId));
            if (sess != null && sess.MaxPduSize > 23) chunk = sess.MaxPduSize - 3;
            if (sess != null) sess.MaintainConnection = true;
        } catch { }

        tx.ValueChanged += (c, e) => {
            var r = DataReader.FromBuffer(e.CharacteristicValue);
            var b = new byte[r.UnconsumedBufferLength];
            r.ReadBytes(b);
            try { lock (netLock) net.Write(b, 0, b.Length); } catch { done = true; }
        };
        dev.ConnectionStatusChanged += (d, o) => {
            if (d.ConnectionStatus == BluetoothConnectionStatus.Disconnected) { done = true; try { net.Close(); } catch { } }
        };
        var st = await W(tx.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify));
        if (st != GattCommunicationStatus.Success) throw new Exception("Benachrichtigung nicht möglich (" + st + ")");

        // App -> Pico: alles weiterreichen, in Stuecken passend zur Paketgroesse
        var buf = new byte[512];
        while (!done) {
            int n;
            try { n = await net.ReadAsync(buf, 0, buf.Length); } catch { break; }
            if (n <= 0) break;
            for (int p = 0; p < n; p += chunk) {
                int len = Math.Min(chunk, n - p);
                var dw = new DataWriter();
                var part = new byte[len];
                Array.Copy(buf, p, part, 0, len);
                dw.WriteBytes(part);
                var ws = await W(rx.WriteValueWithResultAsync(dw.DetachBuffer(), GattWriteOption.WriteWithResponse));
                if (ws.Status != GattCommunicationStatus.Success) throw new Exception("Senden fehlgeschlagen (" + ws.Status + ")");
            }
        }
        done = true;
        try { svc.Dispose(); } catch { }
        try { dev.Dispose(); } catch { }
    }
}
