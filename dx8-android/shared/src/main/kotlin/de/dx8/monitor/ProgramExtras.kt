package de.dx8.monitor

import de.dx8.monitor.ProgramMemory.Field

/**
 * Typ-spezifische Programmfelder, die nicht fuer alle Akkutypen gelten: Ni (NiMH/NiCd), NiZn, Pb, Power,
 * dazu die Sicherheitsgrenzen beim Entladen und beim Laden fuer Nicht-Li-Typen.
 *
 * Lage im Speicher: Junsi "iCharger X/S MODBUS Protocol V2.0", struct MEMORY (192 Byte). Am DX8 (FW 1.19) am
 * 30.11.2026 mit Fotos des Displays gegengeprueft: Pb (6S, Normal, 2,40/1,80 V), NiMH (Auto, Reflex, 0,8 V),
 * NiCd (Normal), NiZn (Auto, "Ohne Bal.", 1,90/1,10 V), Power (12,8 V / 10 A, Optionen aus).
 *
 * Beide Oberflaechen (Android, Windows) zeigen diese Felder generisch an: je Abschnitt im passenden
 * Assistenten-Schritt (step 0 Akku, 1 Laden, 3 Entladen), Profi-Abschnitte eingeklappt.
 */
object ProgramExtras {
    private val PM = ProgramMemory

    // ---------------------------------------------------------------- Akkutypen
    const val NIMH = 5; const val NICD = 6; const val NIZN = 7; const val PB = 8; const val POWER = 9

    fun isLi(type: Int) = type in 0..4
    fun isNi(type: Int) = type == NIMH || type == NICD
    /** Ladeart mit Balancer-Wahl (Li-Felder 0x41/0x47): alle Li-Typen und – am DX8 bestaetigt – NiZn. */
    fun usesBalancer(type: Int) = isLi(type) || type == NIZN

    // ---------------------------------------------------------------- Feldarten
    sealed class Item { abstract val label: String; abstract val off: Int; abstract val size: Int }
    /** Zahlenwert mit Schieberegler. */
    class Num(val field: Field) : Item() {
        override val label get() = field.label; override val off get() = field.off; override val size get() = field.size
    }
    /** Auswahl aus festen Werten (Index = gespeicherter Wert). Unbekannte Werte bleiben erhalten. */
    class Choice(override val label: String, override val off: Int, override val size: Int, val options: List<String>,
                 val first: Int = 0) : Item() {
        fun name(v: Int) = options.getOrNull(v - first) ?: "Wert $v"
    }
    /** Ein/Aus: ganzes Feld (bit = null, 0/1) oder ein einzelnes Bit. */
    class Toggle(override val label: String, override val off: Int, override val size: Int, val bit: Int? = null) : Item() {
        fun isOn(m: ByteArray): Boolean = PM.get(m, off, size).let { if (bit == null) it != 0L else (it shr bit) and 1L == 1L }
        fun set(m: ByteArray, on: Boolean) {
            val v = PM.get(m, off, size)
            PM.put(m, off, size, if (bit == null) (if (on) 1L else 0L) else if (on) v or (1L shl bit) else v and (1L shl bit).inv())
        }
    }

    /** Abschnitt im Assistenten: step = Seite (0 Akku, 1 Laden, 3 Entladen), pro = eingeklappter Profi-Bereich. */
    class Section(val title: String, val step: Int, val pro: Boolean, val items: List<Item>)

    // ---------------------------------------------------------------- Felder (App-Grenzen bewusst eng)
    const val OFF_NI_CELL = 0x3F
    const val OFF_PB_CELL = 0x40
    const val OFF_NI_MODE_C = 0x43
    const val OFF_PB_MODE_C = 0x45
    const val OFF_NIZN_CELL = 0xA5
    const val OFF_POWER_V = 0xB9
    const val OFF_POWER_I = 0xBB
    const val OFF_POWER_SET = 0xBD

    private fun cells(first: Int, max: Int, auto: Boolean) =
        (if (auto) listOf("Auto") else emptyList()) + (first..max).map { "${it}S" }

    val NI_CELLS = Choice("Zellenzahl", OFF_NI_CELL, 1, cells(1, 25, true))
    val PB_CELLS = Choice("Zellenzahl", OFF_PB_CELL, 1, cells(1, 15, false), first = 1)
    val NIZN_CELLS = Choice("Zellenzahl", OFF_NIZN_CELL, 1, cells(1, 20, true))

    val NI_MODE = Choice("Ladeart", OFF_NI_MODE_C, 1, listOf("Normal", "Reflex"))
    val PB_MODE = Choice("Ladeart", OFF_PB_MODE_C, 1, listOf("Normal"))           // weitere Werte am DX8 unbekannt

    val NI_PEAK = Field("Delta-Peak Empfindlichkeit", 0x6C, 2, 1, "mV", 1.0, 20.0, 0, 1.0)
    val NI_PEAK_DELAY = Field("Delta-Peak Verzögerung", 0x6E, 2, 1, "min", 0.0, 20.0, 0, 1.0)
    val NI_TRICKLE = Toggle("Erhaltungsladung", 0x70, 2)
    val NI_TRICKLE_I = Field("Erhaltungsladestrom", 0x72, 2, 100, "A", 0.02, 1.0, 2, 0.01)
    val NI_TRICKLE_T = Field("Erhaltungsladung Dauer", 0x74, 2, 1, "min", 1.0, 999.0, 0, 1.0)
    val NI_ZERO = Toggle("Laden ab 0 V erlaubt", 0x76, 2)
    val NI_DCHG_V = Field("Entlade-Ende je Zelle", 0x78, 2, 1000, "V", 0.1, 1.1, 2, 0.05)

    val PB_CHG_V = Field("Ladeschluss je Zelle", 0x7A, 2, 1000, "V", 2.1, 2.5, 2, 0.01)
    val PB_DCHG_V = Field("Entlade-Ende je Zelle", 0x7C, 2, 1000, "V", 1.5, 2.1, 2, 0.05)
    val PB_FLOAT = Toggle("Erhaltungsladung (Float)", 0x7E, 2)
    val PB_FLOAT_V = Field("Erhaltungsspannung je Zelle", 0x80, 2, 1000, "V", 2.1, 2.4, 2, 0.01)

    val NIZN_CHG_V = Field("Ladeschluss je Zelle", 0xA1, 2, 1000, "V", 1.7, 2.0, 2, 0.01)
    val NIZN_DCHG_V = Field("Entlade-Ende je Zelle", 0xA3, 2, 1000, "V", 0.9, 1.4, 2, 0.05)

    /** Netzteil-Betrieb ("Power", Menue M13): Bereich wie am DX8-Display beobachtet (2–36,5 V, 1–30 A). */
    val POWER_V = Field("Ausgangsspannung", OFF_POWER_V, 2, 1000, "V", 2.0, 36.5, 1, 0.1)
    val POWER_I = Field("Strombegrenzung", OFF_POWER_I, 2, 100, "A", 1.0, 30.0, 1, 0.1)
    val POWER_LOCK = Toggle("Schloss", OFF_POWER_SET, 2, bit = 0)
    val POWER_AUTOSTART = Toggle("Auto start", OFF_POWER_SET, 2, bit = 1)
    val POWER_LIVE = Toggle("Live update", OFF_POWER_SET, 2, bit = 2)

    // Sicherheit beim Entladen (wie die Ladegrenzen 0x8D/0x8F/0x91)
    val SAFE_D_TEMP = Field("Abschalttemperatur (Entladen)", 0x97, 2, 10, "°C", 20.0, 80.0, 0, 1.0)
    val SAFE_D_CAP = Field("Maximale Kapazität (Entladen)", 0x95, 2, 1, "%", 50.0, 200.0, 0, 5.0)
    val SAFE_D_TIME = Field("Entladezeit Vorgabe", 0x93, 2, 1, "min", 0.0, 720.0, 0, 10.0, zeroText = "Aus")

    // ---------------------------------------------------------------- je Akkutyp
    fun sections(type: Int): List<Section> {
        val out = ArrayList<Section>()
        val safetyD = Section("Für Profis: Sicherheit beim Entladen", 3, true, listOf(SAFE_D_TEMP, SAFE_D_CAP, SAFE_D_TIME).map { Num(it) })
        // Ladesicherheit: bei Li im Untermenue "Sicherheit …", sonst direkt im Profi-Bereich
        val safetyC = Section("Für Profis: Sicherheit beim Laden", 1, true, PM.SAFETY_FIELDS.map { Num(it) })
        when {
            isNi(type) -> {
                out += Section("", 0, false, listOf(NI_CELLS))
                out += Section("", 1, false, listOf(NI_MODE))
                out += Section("Für Profis: Delta-Peak und Erhaltungsladung", 1, true,
                    listOf(Num(NI_PEAK), Num(NI_PEAK_DELAY), NI_TRICKLE, Num(NI_TRICKLE_I), Num(NI_TRICKLE_T), NI_ZERO))
                out += safetyC
                out += Section("", 3, false, listOf(Num(NI_DCHG_V)))
                out += safetyD
            }
            type == NIZN -> {
                out += Section("", 0, false, listOf(NIZN_CELLS))
                out += Section("", 1, false, listOf(Num(NIZN_CHG_V)))
                out += safetyC
                out += Section("", 3, false, listOf(Num(NIZN_DCHG_V)))
                out += safetyD
            }
            type == PB -> {
                out += Section("", 0, false, listOf(PB_CELLS))
                out += Section("", 1, false, listOf(PB_MODE, Num(PB_CHG_V)))
                out += Section("Für Profis: Erhaltungsladung", 1, true, listOf(PB_FLOAT, Num(PB_FLOAT_V)))
                out += safetyC
                out += Section("", 3, false, listOf(Num(PB_DCHG_V)))
                out += safetyD
            }
            type == POWER -> {
                out += Section("Netzteil", 0, false, listOf(Num(POWER_V), Num(POWER_I), POWER_LOCK, POWER_AUTOSTART, POWER_LIVE))
            }
            isLi(type) -> out += safetyD
        }
        return out
    }

    fun items(type: Int): List<Item> = sections(type).flatMap { it.items }

    /** Feld ausserhalb des App-Bereichs bzw. ungeschrieben (z. B. 0xFFFF)? Dann zeigt der Regler den naechsten gueltigen Wert. */
    fun rawOf(item: Item, m: ByteArray): Long = PM.get(m, item.off, item.size)

    /** Anzeige eines Werts (fuer die Zusammenfassung der Aenderungen). */
    fun text(item: Item, m: ByteArray): String = when (item) {
        is Num -> item.field.text(item.field.raw(m))
        is Choice -> item.name(PM.get(m, item.off, item.size).toInt())
        is Toggle -> if (item.isOn(m)) "an" else "aus"
    }

    /** Geaenderte Zusatzfelder als Text "Name: alt → neu". */
    fun changes(type: Int, old: ByteArray, new: ByteArray): List<String> =
        items(type).mapNotNull { it ->
            val a = text(it, old); val b = text(it, new)
            if (a != b) "${it.label}:  $a → $b" else null
        }.distinct()

    /** Alle Bytes der Zusatzfelder (fuer die Kontrolle nach dem Schreiben). */
    fun bytes(type: Int): List<Int> = items(type).flatMap { (0 until it.size).map { i -> it.off + i } }.distinct()

    /**
     * Vom Lader nie beschriebene Bereiche (0xFF) auf Werksstandard setzen, wenn ein neues Programm daraus entsteht.
     * Gesehen bei der NiZn-Vorlage: ab 0xB2 (User und Netzteil) alles 0xFF. Werksstandard Netzteil: 5,00 V / 15,00 A.
     */
    fun fixUnwritten(m: ByteArray) {
        if (PM.get(m, OFF_POWER_V, 2) == 0xFFFFL && PM.get(m, OFF_POWER_I, 2) == 0xFFFFL) {
            PM.put(m, OFF_POWER_V, 2, 5000); PM.put(m, OFF_POWER_I, 2, 1500); PM.put(m, OFF_POWER_SET, 2, 0)
        }
    }

    /**
     * Welche Standardfelder (ProgramMemory.fields) fuer den Typ gelten: Ni und Pb ohne Lade-/Entlade-Endstrom
     * (dort beenden Delta-Peak bzw. Spannung den Vorgang), Power ganz ohne Lade-/Entladewerte.
     */
    fun showsField(type: Int, off: Int): Boolean = when {
        type == POWER -> false
        isNi(type) || type == PB -> off != 0x66 && off != 0x68
        else -> true
    }
}
