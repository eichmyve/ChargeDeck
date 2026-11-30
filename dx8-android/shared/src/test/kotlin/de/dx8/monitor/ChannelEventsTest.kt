package de.dx8.monitor

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import java.util.Locale

class ChannelEventsTest {
    @Before fun locale() = Locale.setDefault(Locale.US)

    private fun ch(run: Int, currentCa: Int = 0, err: Int = 0, capMah: Long = 0, uoutMv: Int = 12600, dialog: Int = 0) =
        ChannelData.parse(Samples.channelRegs(run = run, currentCa = currentCa, err = err, capMah = capMah, uoutMv = uoutMv, dialog = dialog))

    private fun kinds(l: List<ChannelEvent>) = l.map { it.kind }

    @Test fun finishedWhenChargeEnds() {
        val e = ChannelEvents.detect(1, ch(7, 180, capMah = 1500), ch(0, capMah = 1500, uoutMv = 12600), 100_000)
        assertEquals(listOf(ChannelEvent.Kind.FINISHED), kinds(e))
        assertEquals("Kanal 2 fertig", e[0].title)
        assertTrue(e[0].text, e[0].text.startsWith("Laden beendet · 1500 mAh · 12.600 V"))
    }

    @Test fun finishedCode40() {
        // Display "Fertig" = Run 40 (22.11.2026, Storage auf Kanal 1)
        val done = ch(40, capMah = 21, uoutMv = 11568)
        assertEquals("Fertig", done.runText)
        assertTrue(!done.isActive && done.isFinished)
        val e = ChannelEvents.detect(0, ch(10, 10, capMah = 21), done, 1_000, userActionMs = 900)   // auch kurz nach Bedienung
        assertEquals(listOf(ChannelEvent.Kind.FINISHED), kinds(e))
        assertTrue(ChannelEvents.detect(0, done, done, 2_000).isEmpty())          // nur einmal
        assertTrue(ChannelEvents.detect(0, done, ch(0), 3_000).isEmpty())         // Fertig -> Bereit: nichts Neues
        assertEquals(MainAct.START, ChannelLogic.mainAct(done))                   // Hauptknopf: Start statt Halten
        assertEquals(null, ChannelLogic.lockReason(listOf(done, ch(0))))          // Einstellungen erlaubt
    }

    @Test fun noFinishedWhenUserStoppedInApp() {
        assertTrue(ChannelEvents.detect(0, ch(7, 180), ch(0), 100_000, userActionMs = 95_000).isEmpty())
        // lange nach der Bedienung: wieder melden
        assertEquals(1, ChannelEvents.detect(0, ch(7, 180), ch(0), 100_000, userActionMs = 50_000).size)
    }

    @Test fun noFinishedFromWaitingDialogOrIrOrIdle() {
        assertTrue(ChannelEvents.detect(0, ch(ChannelLogic.RUN_WAITING), ch(0), 1).isEmpty())
        assertTrue(ChannelEvents.detect(0, ch(ChannelLogic.RUN_IR), ch(0), 1).isEmpty())
        assertTrue(ChannelEvents.detect(0, ch(0), ch(0), 1).isEmpty())
        assertTrue(ChannelEvents.detect(0, ch(1), ch(0), 1).isEmpty())          // Halten -> Bereit
        assertTrue(ChannelEvents.detect(0, null, ch(0), 1).isEmpty())
    }

    @Test fun errorOnlyOnce() {
        val e = ChannelEvents.detect(0, ch(7), ch(41, err = 0x0D05), 1)
        assertEquals(listOf(ChannelEvent.Kind.ERROR), kinds(e))
        assertEquals("Kanal 1: Fehler 1305", e[0].title)
        assertTrue(ChannelEvents.detect(0, ch(41, err = 0x0D05), ch(41, err = 0x0D05), 2).isEmpty())
    }

    @Test fun dialogOnlyOnce() {
        assertEquals(listOf(ChannelEvent.Kind.DIALOG), kinds(ChannelEvents.detect(0, ch(11), ch(12), 1)))
        assertTrue(ChannelEvents.detect(0, ch(12), ch(12), 2).isEmpty())
    }

    @Test fun shortStatus() {
        assertEquals("K1 Laden +1.80 A 62 mAh", ChannelEvents.short(0, ch(7, 180, capMah = 62)))
        assertEquals("K2 Bereit", ChannelEvents.short(1, ch(0)))
        assertEquals("K1 –", ChannelEvents.short(0, null))
    }

    // Am DX8 gesehen: "Zellenzahl pruefen – Einstellung uebernehmen? Ja/Nein" = Startpruefung (5) mit Fehler 2800 (0x1C00)
    @Test fun cellCountQuestionIsAQuestionNotAnError() {
        val q = ch(5, err = 0x1C00, uoutMv = 12259)
        assertTrue(ChannelLogic.cellCountQuestion(q))
        assertTrue(ChannelLogic.hasQuestion(q))
        assertTrue(ChannelLogic.cellCountQuestion(ch(41, err = 0x1C00)))
        assertEquals("Zellenzahl prüfen", ChannelLogic.badgeText(q))
        assertEquals(null, ChannelLogic.errorLine(ch(41, err = 0x1C00)))
        assertTrue(ChannelLogic.cellCountText(q).contains("12.259 V"))
        // anderer Fehler oder alter Code bei Bereit: keine Rueckfrage
        assertTrue(!ChannelLogic.hasQuestion(ch(41, err = 0x1803)))
        assertTrue(!ChannelLogic.hasQuestion(ch(0, err = 0x1C00)))
        // Ereignis: Rueckfrage statt Fehler, kein "fertig" nach Nein
        val e = ChannelEvents.detect(1, ch(5), q, 100_000)
        assertEquals(listOf(ChannelEvent.Kind.DIALOG), kinds(e))
        assertEquals("Kanal 2: Zellenzahl prüfen", e[0].title)
        assertEquals(listOf(ChannelEvent.Kind.DIALOG), kinds(ChannelEvents.detect(1, ch(5), ch(41, err = 0x1C00), 100_000)))
        assertTrue(ChannelEvents.detect(1, q, ch(0), 100_000).none { it.kind == ChannelEvent.Kind.FINISHED })
        assertTrue(ChannelLogic.cellCountText(q).contains("Einstellung übernehmen?"))
        // erste Phase am DX8: Startpruefung ohne Fehler, Dialog 0x0035 (spaeter 0x7035 mit Fehler 2800)
        assertTrue(ChannelLogic.cellCountQuestion(ch(5, dialog = 0x0035)))
        assertTrue(ChannelLogic.cellCountQuestion(ch(5, err = 0x1C00, dialog = 0x7035)))
        assertTrue(!ChannelLogic.hasQuestion(ch(5, dialog = 0x3500)))     // nur alte Rueckfrage im oberen Byte
        assertTrue(!ChannelLogic.hasQuestion(ch(0, dialog = 0x0035)))     // Bereit: keine Rueckfrage
        assertEquals(listOf(ChannelEvent.Kind.DIALOG), kinds(ChannelEvents.detect(0, ch(5), ch(5, dialog = 0x0035), 100_000)))
        assertEquals("Kanal 2: Verbindungsfehler (Fehler 1305)", ChannelLogic.startRejectedTitle(1, 1305))
        assertEquals("Kanal 1: Start abgelehnt (Fehler 9999)", ChannelLogic.startRejectedTitle(0, 9999))
    }

    // Am DX8 gesehen: zeitweise Platzhalter 0x8000 (Run 32768, Strom -327.68 A, Fehler 0x8000) im Wechsel mit Bereit
    @Test fun placeholderReadingsGiveNoEvents() {
        val bad = ch(0x8000, currentCa = 0x8000, err = 0x8000)
        assertTrue(!bad.plausible)
        assertTrue(ch(0).plausible)
        assertTrue(ChannelEvents.detect(0, bad, ch(0), 100_000).isEmpty())
        assertTrue(ChannelEvents.detect(0, ch(0), bad, 100_000).isEmpty())
        var n = 0
        val c = ChannelData.readPlausible { n++; if (n < 2) bad else ch(0) }
        assertTrue(c.plausible); assertEquals(2, n)
    }

    @Test fun powerRunCodes() {
        assertEquals("Power startet", ch(44).runText)
        assertEquals("Power Output", ch(46).runText)
    }
}
