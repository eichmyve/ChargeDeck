package de.dx8.desktop

import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.ImageComposeScene
import androidx.compose.ui.unit.Density
import androidx.compose.ui.unit.DpSize
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.MenuBar
import androidx.compose.ui.window.Notification
import androidx.compose.ui.window.Tray
import androidx.compose.ui.window.Window
import androidx.compose.ui.window.application
import androidx.compose.ui.window.rememberTrayState
import androidx.compose.ui.window.rememberWindowState
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.painter.ColorPainter
import de.dx8.monitor.AppTheme
import java.io.File
import java.util.prefs.Preferences
import javax.swing.SwingUtilities

fun main(args: Array<String>) {
    // Bild der Oberflaeche ohne Fenster erzeugen (Pruefung/Anleitung): --screenshot datei.png [--light]
    // Pruefung des Installers: DX8 am USB nur auflisten (nichts senden) und Ergebnis in eine Datei schreiben
    args.indexOf("--usbtest").let { i ->
        if (i >= 0) {
            val r = try { "DX8 gefunden: " + WinHidLink.findAll().size } catch (e: Throwable) { "Fehler: $e" }
            File(args[i + 1]).writeText(r); kotlin.system.exitProcess(0)
        }
    }
    // Zustand beider Kanaele nur lesen: --channels
    if ("--channels" in args) {
        val dev = WinHidLink.open()
        try {
            val c = de.dx8.monitor.ChargerControl(dev)
            val n = args.getOrNull(args.indexOf("--channels") + 1)?.toIntOrNull() ?: 1
            for (r in 1..n) {
            if (r > 1) Thread.sleep(1000)
            println("Statuswort 0x%04X (Bit4 Rueckfrage=%d)".format(dev.read(4, 0, 12)[11], (dev.read(4, 0, 12)[11] shr 4) and 1))
            for (k in 0..1) c.channel(k).let { ch ->
                println("Kanal ${k + 1}: ${ch.runText} (Code ${ch.run}) · %.3f V · %+.2f A · %d mAh · Laufzeit %d s · Fehler %d%s · Dialog 0x%04X · Zellen %s".format(
                    ch.uoutV, ch.currentA, ch.capMah, ch.ts / 1000, de.dx8.monitor.errCode(ch.err),
                    de.dx8.monitor.ERR_TEXT[de.dx8.monitor.errCode(ch.err)]?.let { " ($it)" } ?: "", ch.dialog,
                    ch.cells.joinToString("/")))
            }
            }
        } finally { dev.close() }
        kotlin.system.exitProcess(0)
    }
    // Alle Register roh lesen (nur lesen): --regs [wiederholungen]
    if ("--regs" in args) {
        val dev = WinHidLink.open()
        try {
            val n = args.getOrNull(args.indexOf("--regs") + 1)?.toIntOrNull() ?: 1
            fun dump(name: String, a: IntArray) = println("$name: " + a.withIndex().joinToString(" ") { (i, v) -> "$i=$v" })
            for (r in 1..n) {
                if (r > 1) Thread.sleep(1000)
                println("--- Lesung $r")
                dump("INFO 0x0000", dev.read(4, 0, 12))
                for (k in 1..2) dump("KANAL$k 0x%04X".format(k * 0x100), dev.readMany(4, k * 0x100, 88))
                dump("STEUER 0x8000", dev.read(3, 0x8000, 7))
                if (r == 1) dump("SYSTEM 0x8400", dev.readMany(3, 0x8400, 90))
            }
        } finally { dev.close() }
        kotlin.system.exitProcess(0)
    }
    // Test: Kanal stoppen (falls aktiv) und Programm auf Platz neu starten: --restart <kanal 1|2> <platz> [betriebsart]
    args.indexOf("--restart").let { i ->
        if (i >= 0) {
            val k = args[i + 1].toInt() - 1; val slot = args[i + 2].toInt(); val op = args.getOrNull(i + 3)?.toIntOrNull() ?: 0
            val dev = WinHidLink.open()
            try {
                val c = de.dx8.monitor.ChargerControl(dev)
                if (c.channel(k).run != 0) { println("Stopp Kanal ${k + 1} …"); c.stop(k) }
                val p = de.dx8.monitor.Program.readAll(dev).firstOrNull { it.slot == slot } ?: error("Platz $slot nicht gefunden")
                println("Start %02d %s (Platz %d, %s) Betriebsart %d auf Kanal %d".format(p.pos, p.name, p.slot, p.typeName, op, k + 1))
                c.start(p, op, k, null)
                Thread.sleep(1500)
                c.channel(k).let { ch -> println("Kanal ${k + 1}: ${ch.runText} (Code ${ch.run}) · %.3f V · %+.2f A".format(ch.uoutV, ch.currentA)) }
            } catch (e: Exception) { println("FEHLER: ${e.message}") } finally { dev.close() }
            kotlin.system.exitProcess(0)
        }
    }
    // Programme nur lesen und als Uebersicht ausgeben (zum Vergleich mit dem Display): --dump-programs <ordner>
    args.indexOf("--dump-programs").let { i -> if (i >= 0) { dumpPrograms(File(args[i + 1])); kotlin.system.exitProcess(0) } }
    val shot = args.indexOf("--screenshot")
    if (shot >= 0) {
        val open = args.indexOf("--open").let { if (it >= 0) args.getOrNull(it + 1) else null }
        val zoom = args.indexOf("--zoom").let { if (it >= 0) args.getOrNull(it + 1)?.toFloatOrNull() else null } ?: 1.3f
        val w = args.indexOf("--size").let { if (it >= 0) args.getOrNull(it + 1) else null }?.split('x')?.mapNotNull { it.toIntOrNull() }
        screenshot(File(args[shot + 1]), if ("--light" in args) AppTheme.LIGHT else AppTheme.DARK, open, zoom,
            w?.getOrNull(0) ?: 1600, w?.getOrNull(1) ?: 1000); return
    }

    val prefs = Preferences.userRoot().node("de/dx8/chargedeck")
    val model = AppModel()
    // Fehlersuche: unerwartetes Beenden im Protokoll sichtbar machen
    Thread.setDefaultUncaughtExceptionHandler { th, e -> System.err.println("Unbehandelter Fehler in ${th.name}: $e"); e.printStackTrace() }
    Runtime.getRuntime().addShutdownHook(Thread { println("ChargeDeck beendet") })
    application {
        var theme by remember { mutableStateOf(AppTheme.byId(prefs.get("theme", "dark"))) }
        var zoom by remember { mutableStateOf(prefs.getFloat("zoom", 1.3f)) }
        val tray = rememberTrayState()
        // Ereignisse (fertig, Fehler, Rueckfrage, Schutz-Stopp) als Windows-Benachrichtigung
        LaunchedEffect(model.events.size) {
            while (model.events.isNotEmpty()) {
                val ev = model.events.removeAt(0)
                tray.sendNotification(Notification(ev.title, ev.text,
                    if (ev.kind == de.dx8.monitor.ChannelEvent.Kind.ERROR) Notification.Type.Error else Notification.Type.Info))
            }
        }
        Tray(icon = ColorPainter(Color(theme.accent)), state = tray, tooltip = "ChargeDeck")
        Window(
            onCloseRequest = { println("Fenster geschlossen (X)"); model.disconnect(); exitApplication() },
            title = "ChargeDeck – iCharger DX8",
            state = rememberWindowState(placement = androidx.compose.ui.window.WindowPlacement.Maximized, size = DpSize(1360.dp, 900.dp))
        ) {
            // Rueckfrage "Zellenzahl pruefen": Fenster nach vorne holen, damit das Popup sichtbar ist
            LaunchedEffect(model.cellAsk) {
                if (model.cellAsk != null) {
                    if (window.extendedState and java.awt.Frame.ICONIFIED != 0) window.extendedState = window.extendedState and java.awt.Frame.ICONIFIED.inv()
                    window.isAlwaysOnTop = true; window.toFront(); window.requestFocus(); window.isAlwaysOnTop = false
                }
            }
            MenuBar {
                Menu("Ansicht") {
                    for (t in AppTheme.ALL) RadioButtonItem(t.title, selected = theme.id == t.id) { theme = t; prefs.put("theme", t.id) }
                    Separator()
                    for (z in ZOOMS) RadioButtonItem("Größe ${(z * 100).toInt()} %", selected = zoom == z) { zoom = z; prefs.putFloat("zoom", z) }
                }
                Menu("Lader") {
                    Item("Verbinden", enabled = !model.connected && !model.demo) { model.connect() }
                    Item("Trennen", enabled = model.connected) { model.disconnect() }
                    Item("Ladeprogramme …", enabled = model.connected || model.demo) { model.openPrograms() }
                    Item("Neues Ladeprogramm …", enabled = (model.connected || model.demo) && model.programs.isNotEmpty()) { model.newProgram() }
                    Item("Programme neu lesen", enabled = model.connected) { model.loadPrograms() }
                    Separator()
                    Item(if (model.demo) "Demo beenden" else "Demo starten") { if (model.demo) model.stopDemo() else model.startDemo() }
                }
            }
            ChargeDeckApp(model, theme, zoom)
        }
    }
}

/**
 * Alle Programme vom DX8 am USB lesen (nur wenn beide Kanaele frei sind) und als Text-Uebersicht plus Rohabbilder
 * ablegen. Schreibt nur die Speicherauswahl 0x8001 (wie die App beim Lesen) und stellt sie danach zurueck.
 */
private fun dumpPrograms(dir: File) {
    val PM = de.dx8.monitor.ProgramMemory
    dir.mkdirs()
    val dev = WinHidLink.open()
    try {
        val ctl = de.dx8.monitor.ChargerControl(dev)
        val chs = listOf(ctl.channel(0), ctl.channel(1))
        de.dx8.monitor.ChannelLogic.lockReason(chs)?.let { println("ABBRUCH: $it"); return }
        val list = de.dx8.monitor.Program.readAll(dev)
        val sb = StringBuilder()
        for (p in list) {
            val m = p.raw
            File(dir, "mem_%02d_slot%02d.bin".format(p.pos, p.slot)).writeBytes(m)
            sb.append("=== %02d  %s   (Platz %d, %s%s)\n".format(p.pos, p.name, p.slot, p.typeName,
                if (p.isBuiltIn) ", Standardprogramm" else ""))
            sb.append("Betriebsarten aktiv: " + de.dx8.monitor.OPERATIONS.filter { p.opEnabled(it.second) }.joinToString { it.first } + "\n")
            if (p.type <= 4) sb.append("Zellen: ${PM.CELL_OPTIONS[p.liCells.coerceIn(0, 8)]}\n")
            for (f in PM.fields(p.type)) sb.append("  %-28s %s %s\n".format(f.label, f.show(m), f.unit))
            if (p.type <= 4) {
                sb.append("  %-28s %s\n".format("Ladeart", PM.chargeModeName(PM.chargeMode(m))))
                sb.append("  %-28s %s\n".format("Bal. Start", PM.balStartName(PM.get(m, PM.OFF_BAL_START, 1).toInt())))
                sb.append("  %-28s %s\n".format("Ladeendstrom-Abschaltung", PM.endModeName(PM.get(m, PM.OFF_LI_BAL_END, 1).toInt())))
                for (f in PM.BAL_FIELDS + PM.RESTORE_FIELDS) sb.append("  %-28s %s\n".format(f.label, f.text(f.raw(m))))
                sb.append("  %-28s %s\n".format("Verzögertes Nachladen", if (PM.get(m, PM.OFF_KEEP_CHARGE, 1) != 0L) "an" else "aus"))
                sb.append("  %-28s %s\n".format(PM.STO_COMP.label, PM.STO_COMP.text(PM.STO_COMP.raw(m))))
                sb.append("  %-28s %s\n".format("Beschleunigte Storage", if (PM.get(m, PM.OFF_FAST_STO, 1) != 0L) "an" else "aus"))
            }
            for (f in PM.SAFETY_FIELDS) sb.append("  %-28s %s\n".format(f.label, f.text(f.raw(m))))
            for (x in de.dx8.monitor.ProgramExtras.items(p.type).filter { it.off !in PM.SAFETY_FIELDS.map { f -> f.off } })
                sb.append("  %-28s %s\n".format(x.label, de.dx8.monitor.ProgramExtras.text(x, m)))
            sb.append("  %-28s %s\n".format("Zyklus Modus", PM.cycleModeName(PM.get(m, PM.OFF_CYCLE_MODE, 1).toInt())))
            for (f in PM.CYCLE_FIELDS) sb.append("  %-28s %s\n".format(f.label, f.text(f.raw(m))))
            val regen = PM.get(m, PM.OFF_REGEN, 2).toInt()
            sb.append("  %-28s %s\n".format("Regenerativ", PM.regenName(regen)))
            if (regen == 2) {
                sb.append("  %-28s %s\n".format("Ausgang verbinden", PM.outputLoadName(PM.get(m, PM.OFF_REG_CH_MODE, 1).toInt())))
                for (f in listOf(PM.OUT_VOLT, PM.OUT_CURR)) sb.append("  %-28s %s\n".format(f.label, f.text(f.raw(m))))
            }
            sb.append("  %-28s %s · Log %s · Log nach Fertig %s · SD %s · Zähler %d\n\n".format("Ausgang/Speicher",
                PM.channelModeName(m), PM.logIntervalText(m), PM.autoSaveName(m), if (PM.saveToSd(m)) "Ja" else "Nein", PM.runCounter(m)))
        }
        File(dir, "programme.txt").writeText(sb.toString())
        // Systembereich (nur lesen) – z. B. um Werte zu finden, die nicht im Programmspeicher stehen
        val sys = de.dx8.monitor.ChargerInfo.read(dev).sys
        File(dir, "system.txt").writeText(sys.withIndex().joinToString("\n") { (i, v) -> "%3d (0x%02X): %d".format(i, i, v) })
        println("${list.size} Programme gelesen -> ${File(dir, "programme.txt").absolutePath}")
    } finally {
        dev.close()
    }
}

/**
 * Demo-Ansicht als PNG rendern (ohne sichtbares Fenster).
 * open: programs | template | start | wizard:SCHRITT[:PROGRAMMPOS][:pro]  (Fenster, die zusaetzlich offen sein sollen)
 */
private fun screenshot(out: File, theme: AppTheme, open: String?, zoom: Float, width: Int, height: Int) {
    val model = AppModel()
    SwingUtilities.invokeAndWait {
        model.startDemo()
        val o = open?.split(':') ?: emptyList()
        when (o.firstOrNull()) {
            "programs" -> model.openPrograms()
            "template" -> model.newProgram()
            "start" -> model.startDialog = 1 to false
            "sources" -> model.showSources = true
            "cells" -> model.cellChart[0] = true
            "wizard" -> {
                val pos = o.getOrNull(2)?.toIntOrNull() ?: 0
                model.programs.getOrNull(pos)?.let { model.editProgram(it, false, o.getOrNull(1)?.toIntOrNull() ?: 0) }
                if ("pro" in o) model.wizard?.let { w -> for (i in w.proOpen.indices) w.proOpen[i] = true; for (i in w.exOpen.indices) w.exOpen[i] = true }
            }
        }
    }
    SwingUtilities.invokeAndWait { }            // ausstehende UI-Updates (Protokoll) abarbeiten
    val scene = ImageComposeScene(width, height, Density(1f)) { ChargeDeckApp(model, theme, zoom) }
    scene.render(0)
    val img = scene.render(500_000_000)
    out.writeBytes(img.encodeToData()!!.bytes)
    scene.close()
    println("Bild: ${out.absolutePath}")
}
