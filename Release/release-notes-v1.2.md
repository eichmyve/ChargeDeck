ChargeDeck für den Junsi iCharger DX8 (USB-HID / Modbus): Android und Windows.

**Dateien**
- `ChargeDeck-1.2-Testversion-bis-2027-01-24.apk`: Android-Testversion
- `ChargeDeck-Windows-1.2-Testversion-bis-2027-01-24.msi`: Windows-Installer, Testversion
- `ChargeDeck-Anleitung.pdf`: Bedienungsanleitung, Stand 1.2, mit Kapitel 8 „Bluetooth-Brücke“ (Aufbau, Firmware bauen und aufspielen, Passwort, Verbinden)
- `Bluetooth-Bruecke-Loetanleitung.pdf`: Aufbau der Bluetooth-Brücke mit dem Raspberry Pi Pico 2 W

Beide Testversionen laufen bis 24.01.2027 12:00. Danach sind Start sowie Programme anlegen und ändern gesperrt; Stopp, Halten, Weiter und die Anzeige funktionieren weiter. Mit Firmware V1.19 getestet.

**Neu seit 1.1: Bluetooth-Brücke (Raspberry Pi Pico 2 W)**
- Neue Verbindungsart „Bluetooth-Brücke (Pico 2 W)“ in Android und Windows. Der Pico steckt per USB am DX8 und reicht die Daten per Bluetooth LE weiter. Bereit nach etwa 1 Sekunde.
- Anmeldung mit Passwort. Es kann immer nur eine App gleichzeitig verbunden sein.
- Der Schutz der Eingangsbatterie läuft auf dem Pico selbst und stoppt auch ohne verbundene App. Die Android-App überträgt Grenze und Ein/Aus bei jeder Verbindung.
- Windows: Die Bluetooth-Verbindung läuft über den mitgelieferten Helfer `ChargeDeckBle.exe`. Der PC braucht Bluetooth.
- Android: Beim ersten Verbinden fragt Android nach der Berechtigung „Geräte in der Nähe“.
- Firmware, Gehäuse (STL zum Drucken, Schnappdeckel) und Lötanleitung liegen im Ordner `dx8-pico`. Die Firmware wird selbst gebaut: Beim ersten Bauen entsteht ein eigenes, zufälliges Passwort in `src/secret.h`.

**Geändert**
- Die WLAN-Brücke (Raspberry Pi) wird in den Apps nicht mehr angeboten. Verbindung über USB oder die Bluetooth-Brücke.

**Installation**
- Android: APK auf das Tablet kopieren und öffnen; die Installation aus unbekannten Quellen muss erlaubt sein. Die Version ersetzt 1.1 direkt.
- Windows: MSI ausführen. Ab 1.2 trägt der Installer eine eigene Versionsnummer (1.2.0) und ersetzt die installierte Version. Wer noch 1.0/1.1 hat und eine doppelte Installation sieht: die alte unter „Apps“ deinstallieren.
