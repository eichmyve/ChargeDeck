package de.dx8.monitor

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/**
 * Typ-spezifische Felder gegen die echten Speicherabbilder (Demo-Assets = Stand des DX8) und die Werte,
 * die am 30.11.2026 am Display fotografiert wurden.
 */
class ProgramExtrasTest {
    private val X = ProgramExtras
    private val PM = ProgramMemory

    private fun asset(slot: Int) = java.io.File(TestData.ASSETS, "programs/mem_%02d.bin".format(slot)).readBytes()
    private fun mem(slot: Int) = asset(slot)

    @Test fun pbMatchesDisplay() {
        val m = mem(8)                                                  // Platz 8 = Vorlage Pb
        assertEquals(X.PB, m[0x3D].toInt())
        assertEquals("6S", X.PB_CELLS.name(PM.get(m, X.OFF_PB_CELL, 1).toInt()))     // Display: 12V (6S)
        assertEquals("Normal", X.text(X.PB_MODE, m))
        assertEquals("2.40 V", X.PB_CHG_V.text(X.PB_CHG_V.raw(m)))
        assertEquals("1.80 V", X.PB_DCHG_V.text(X.PB_DCHG_V.raw(m)))                // Display: 1.8V/Zelle
    }

    @Test fun nimhAndNicdMatchDisplay() {
        val nimh = mem(5); val nicd = mem(6)
        assertEquals("Auto", X.text(X.NI_CELLS, nimh))
        assertEquals("Reflex", X.text(X.NI_MODE, nimh))                 // Display NiMH: Reflex
        assertEquals("Normal", X.text(X.NI_MODE, nicd))                 // Display NiCd: Normal
        assertEquals("0.80 V", X.NI_DCHG_V.text(X.NI_DCHG_V.raw(nimh)))              // Display: 0.8V
        assertEquals(3L, X.NI_PEAK.raw(nimh)); assertEquals(5L, X.NI_PEAK.raw(nicd))
        assertTrue(X.NI_TRICKLE.isOn(nimh)); assertFalse(X.NI_TRICKLE.isOn(nicd))
    }

    @Test fun niznUsesBalancerModeAndOwnVoltages() {
        val m = mem(7)
        assertTrue(X.usesBalancer(X.NIZN))
        assertEquals("Ohne Bal.", PM.chargeModeName(PM.chargeMode(m)))               // Display: Ohne Bal.
        assertEquals("Auto", X.text(X.NIZN_CELLS, m))
        assertEquals("1.90 V", X.NIZN_CHG_V.text(X.NIZN_CHG_V.raw(m)))
        assertEquals("1.10 V", X.NIZN_DCHG_V.text(X.NIZN_DCHG_V.raw(m)))             // Display: 1.1V/Zelle
    }

    @Test fun powerMatchesDisplay() {
        val m = mem(9)
        assertEquals("12.8 V", X.POWER_V.text(X.POWER_V.raw(m)))
        assertEquals("10.0 A", X.POWER_I.text(X.POWER_I.raw(m)))
        assertFalse(X.POWER_LOCK.isOn(m)); assertFalse(X.POWER_AUTOSTART.isOn(m)); assertFalse(X.POWER_LIVE.isOn(m))
    }

    @Test fun powerOptionBitsAreIndependent() {
        val m = mem(9).copyOf()
        X.POWER_AUTOSTART.set(m, true)
        assertEquals(2L, PM.get(m, X.OFF_POWER_SET, 2))
        X.POWER_LOCK.set(m, true); X.POWER_LIVE.set(m, true)
        assertEquals(7L, PM.get(m, X.OFF_POWER_SET, 2))
        X.POWER_AUTOSTART.set(m, false)
        assertEquals(5L, PM.get(m, X.OFF_POWER_SET, 2))
        assertTrue(X.changes(X.POWER, mem(9), m).any { it.startsWith("Schloss:") })
    }

    @Test fun niznTemplateHasUnwrittenPowerAreaThatGetsDefaults() {
        val m = mem(7).copyOf()
        assertEquals(0xFFFFL, PM.get(m, X.OFF_POWER_V, 2))
        X.fixUnwritten(m)
        assertEquals(5000L, PM.get(m, X.OFF_POWER_V, 2)); assertEquals(1500L, PM.get(m, X.OFF_POWER_I, 2))
        assertEquals(0L, PM.get(m, X.OFF_POWER_SET, 2))
        val ok = mem(9).copyOf(); X.fixUnwritten(ok)
        assertEquals(12800L, PM.get(ok, X.OFF_POWER_V, 2))                           // gueltige Werte bleiben
    }

    @Test fun realProgramsFitTheExtraSliders() {
        val dir = java.io.File(TestData.ASSETS, "programs")
        for (file in dir.listFiles { x -> x.name.endsWith(".bin") }!!) {
            val m = file.readBytes()
            val type = m[0x3D].toInt() and 0xFF
            for (it in X.items(type)) if (it is ProgramExtras.Num)
                assertTrue("${file.name} ${it.label} = ${it.field.show(m)}", it.field.inRange(it.field.raw(m)))
        }
    }

    @Test fun sectionsPerType() {
        assertTrue(X.sections(0).all { it.step == 3 && it.pro })                   // Li: nur Entlade-Sicherheit
        assertEquals(listOf(X.POWER_V, X.POWER_I), X.items(X.POWER).filterIsInstance<ProgramExtras.Num>().map { it.field })
        assertTrue(X.items(X.PB).any { it === X.PB_CELLS })
        // keine Ueberschneidung mit den Standardfeldern
        for (t in 0..9) {
            val std = PM.fields(t).flatMap { f -> (0 until f.size).map { f.off + it } }.toSet()
            assertTrue("Typ $t", X.bytes(t).none { it in std })
        }
    }
}
