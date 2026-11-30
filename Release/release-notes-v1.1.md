ChargeDeck für den Junsi iCharger DX8 (USB-HID / Modbus): Android und Windows.

**Dateien**
- `ChargeDeck-Testversion-bis-2027-01-24.apk`: Android-Testversion
- `ChargeDeck-Windows-Testversion-bis-2027-01-24.msi`: Windows-Installer, Testversion
- `ChargeDeck-Anleitung.pdf`: Bedienungsanleitung

Beide Testversionen laufen bis 24.01.2027 12:00. Danach sind Start sowie Programme anlegen und ändern gesperrt; Stopp, Halten, Weiter und die Anzeige funktionieren weiter. Mit Firmware V1.19 getestet.

**Neu seit 1.0**
- Programm-Assistent: eigene Felder für NiMH/NiCd (Delta-Peak, Erhaltungsladung, Reflex), NiZn, Pb (Float) und Power (Netzteil). Entladesicherheit für alle Typen.
- Power (Netzteil): nur Spannung und Strombegrenzung, nur „Laden“, Start auch ohne angeschlossenen Akku. Status „Power startet“ / „Power Output“.
- Rückfrage „Zellenzahl prüfen“ (Einstellung übernehmen?) erscheint als Fenster mit Ja/Nein; unter Windows kommt das Programmfenster dafür nach vorne.
- Kapazität je Zelle in den Zellzeilen (mit Balancerkabel).
- Zyklus: Anzeige des Durchgangs („Zyklus 2“, bei Start aus der App „Zyklus 1 von 3“), Pause mit mitgezählter Zeit („Pause 01:20“ bzw. „Pause – noch 01:40“).
- Spannung im Batteriesymbol mit Füllbalken zur Zielspannung (bei Start aus der App).
- Neue Texte: Fehler 2800 „Zellenzahl ist höher als eingestellt“, 1305 „Verbindungsfehler“ im Titel.

**Korrekturen**
- Keine falsche „fertig“-Meldung mehr, wenn der Lader kurz Platzhalterwerte (0x8000) liefert.
- „Weiter“ nach „Halten“ setzt nur noch das Programm fort, das auf diesem Kanal aus der App gestartet wurde. Bei einem Start am Lader: am Ladegerät fortsetzen.

**Installation**
- Android: APK auf das Tablet kopieren und öffnen; die Installation aus unbekannten Quellen muss erlaubt sein. Ohne Lader zeigt der Demo-Modus die Oberfläche mit aufgezeichneten Messwerten.
- Windows: MSI ausführen. Eine ältere Version vorher unter „Apps“ deinstallieren, da beide die Versionsnummer 1.0.0 tragen.

Die Anleitung `ChargeDeck-Anleitung.pdf` ist auf dem Stand 1.1.
