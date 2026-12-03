# ChargeDeck Bluetooth-Brücke (Raspberry Pi Pico 2 W)

Der Pico steckt per USB am iCharger DX8 und reicht die Daten per Bluetooth LE an ChargeDeck weiter
(Android und Windows). Er macht dasselbe wie die WLAN-Brücke auf dem Raspberry Pi, braucht aber kein WLAN,
keine SD-Karte und ist nach etwa 1 Sekunde bereit.

```
DX8 ──USB── Pico 2 W ── Bluetooth LE (Nordic-UART-Dienst) ── ChargeDeck
```

- Gerätename: **ChargeDeck-DX8**
- Anmeldung mit Passwort, wie bei der WLAN-Brücke. Das Passwort steht in `src/secret.h`. Die Datei wird beim
  ersten Bauen zufällig erzeugt und ist nicht im Repository.
- **Schutz Eingangsbatterie** läuft auf dem Pico: Jede Sekunde prüft er die Eingangsspannung und stoppt laufende
  Kanäle bei Erreichen der Grenze, auch ohne verbundene App. Grenze und Ein/Aus kommen aus der App und bleiben im
  Flash des Pico gespeichert (Standard: an, 25,2 V).
- Es kann immer nur eine App gleichzeitig verbunden sein.

## Anschluss

Ein USB-C-Kabel zum DX8 ist direkt an den Pico gelötet, die Micro-USB-Buchse bekommt Strom von einer Powerbank.
Schritt für Schritt mit Skizze und Prüfliste: [doku/Loetanleitung.pdf](doku/Loetanleitung.pdf).

| Ader im USB-Kabel (USB-A-auf-C, C-Ende zum DX8) | Am Pico |
|---|---|
| rot, VBUS | Pin 40 (VBUS), Oberseite |
| schwarz, GND | TP1, Unterseite |
| weiss, D− | TP2, Unterseite |
| grün, D+ | TP3, Unterseite |

| Was | Wohin am Pico |
|---|---|
| Powerbank (5 V) | Micro-USB-Buchse, mit **Ladekabel ohne Datenleitungen** |
| Diagnose (optional) | Pin 1 (GP0, TX) an einen USB-Seriell-Wandler, 115200 Baud |

TP2/TP3 hängen parallel an der Micro-USB-Buchse. Deshalb an der Buchse nur ein reines Ladekabel: Viele
Powerbanks verbinden D+ und D− intern, das stört die Verbindung zum DX8. Über VBUS bekommt auch der DX8-Anschluss
die 5 V.

**LED:** aus = kein DX8 erkannt, an = DX8 erkannt, blinkt = App verbunden.

## Firmware aufspielen

1. Kabel vom DX8 abziehen. BOOTSEL-Taste am Pico gedrückt halten und den Pico per Micro-USB **am PC**
   einstecken.
2. Es erscheint ein Laufwerk „RP2350“. Die Datei `build/dx8pico.uf2` darauf ziehen. Der Pico startet neu.
3. Vom PC abziehen, Powerbank anschließen und den DX8 wieder einstecken.

## Bauen (Windows)

Benötigt: Arm GNU Toolchain (arm-none-eabi), CMake, Ninja, pico-sdk 2.x mit den Untermodulen tinyusb, btstack und
cyw43-driver, die vorgebauten Programme `pioasm` und `picotool` (pico-sdk-tools) sowie Python 3.

```
cmake -S . -B build -G Ninja -DPICO_SDK_PATH=<pico-sdk> -Dpioasm_DIR=<tools>/pioasm -Dpicotool_DIR=<picotool>
cmake --build build
```

## In ChargeDeck

- **Android:** Einstellungen → Verbindung → „Über Bluetooth-Brücke (Pico 2 W)“, Passwort eintragen. Beim ersten
  Mal fragt Android nach der Berechtigung „Geräte in der Nähe“.
- **Windows:** „Verbindung …“ → „Bluetooth-Brücke (Pico 2 W)“, Passwort eintragen. Die App startet dafür den
  kleinen Helfer `ChargeDeckBle.exe`. Der PC braucht Bluetooth.

## Gehäuse

Zweiteilig mit Schnappdeckel, gezeichnet in SolidWorks 2019 (Ordner `gehaeuse/`). Druckdateien:
`gehaeuse/solidworks/ChargeDeck-Pico-Unterteil.STL` und `ChargeDeck-Pico-Deckel.STL` (PETG empfohlen, Deckel mit
der Schrift nach unten drucken). Die Teile erzeugen die C#-Programme `SwGehaeuse.cs` und `SwBaugruppe.cs` über die
SolidWorks-API, `SwStl.cs` speichert die STL-Dateien.

Das 3D-Modell des Pico W ist nicht im Repository. Für die Baugruppe die STEP-Datei von Raspberry Pi
(Pico W, „PicoW.stp“) nach `gehaeuse/solidworks/pico-w-offiziell/` legen.
