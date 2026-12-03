/*
 * ChargeDeck Bluetooth-Bruecke fuer den Junsi iCharger DX8 auf dem Raspberry Pi Pico 2 W.
 *
 *   DX8 --USB (Pico als Host)-- Pico 2 W --Bluetooth LE, Nordic-UART-Dienst-- ChargeDeck (Android / Windows)
 *
 * Protokoll wie die WLAN-Bruecke (dx8-bridge/dx8bridge.py), nur ueber den UART-Byte-Strom statt TCP:
 *   1. Anmeldung: App sendet "DX8BRIDGE 1 <token>\n" -> "OK 1\n" oder "ERR <grund>\n" (dann Trennung).
 *   2. Danach je Anfrage genau 64 Byte:
 *      - Modbus-HID-Frame [Laenge, 0x30, Funktion, ...]: geht an den Lader, die passende 64-Byte-Antwort zurueck.
 *        Ohne passende Antwort kommt nichts (die App laeuft in ihren Timeout).
 *      - Steuer-Frame [0xFF, 'G', an, mV hi, mV lo]: Schutz setzen -> Antwort gleiches Format (aktueller Stand)
 *                     [0xFF, 'P']                    : Ping -> [0xFF, 'P', 1]
 * Eingangsschutz: Der Pico liest jede Sekunde die Eingangsspannung und stoppt laufende Kanaele bei Erreichen
 * der Grenze, auch ohne verbundene App. Grenze und Ein/Aus werden im Flash gespeichert.
 *
 * LED: aus = kein DX8 am USB, an = DX8 erkannt, blinkt = App verbunden und angemeldet.
 * Diagnose-Ausgaben ueber UART0 (GP0 TX, 115200 Baud).
 */
#include <stdio.h>
#include <string.h>

#include "pico/stdlib.h"
#include "pico/cyw43_arch.h"
#include "pico/btstack_flash_bank.h"
#include "pico/flash.h"
#include "hardware/flash.h"
#include "hardware/watchdog.h"
#include "dx8usb.h"
#include "btstack.h"
#include "ble/gatt-service/nordic_spp_service_server.h"

#include "dx8.h"        // aus dx8.gatt erzeugt
#include "secret.h"     // DX8_TOKEN, von CMake einmalig erzeugt

#define FRAME 64
#define DX8_VID 0x0483
#define DX8_PID 0x5751
#define UNLOCK 0x55AA
#define DEVICE_NAME "ChargeDeck-DX8"

// ------------------------------------------------------------------------------------------------ Einstellungen
#define CFG_MAGIC 0x44583847u   // "DX8G"
#define CFG_OFFSET (PICO_FLASH_BANK_STORAGE_OFFSET - FLASH_SECTOR_SIZE)

typedef struct {
    uint32_t magic;
    uint32_t enabled;
    uint32_t limit_mv;
    uint32_t check;
} cfg_t;

static cfg_t cfg = { CFG_MAGIC, 1, 25200, 0 };

static uint32_t cfg_check(const cfg_t *c) { return c->magic ^ (c->enabled * 0x9E3779B1u) ^ (c->limit_mv * 0x85EBCA77u) ^ 0xA5A5A5A5u; }

static void cfg_load(void) {
    const cfg_t *f = (const cfg_t *)(XIP_BASE + CFG_OFFSET);
    if (f->magic == CFG_MAGIC && f->check == cfg_check(f) && f->limit_mv >= 5000 && f->limit_mv <= 60000) cfg = *f;
    printf("Schutz: %s, Grenze %lu mV\n", cfg.enabled ? "an" : "aus", (unsigned long)cfg.limit_mv);
}

static void cfg_write_flash(void *param) {
    static uint8_t page[FLASH_PAGE_SIZE];
    memset(page, 0xFF, sizeof page);
    memcpy(page, param, sizeof(cfg_t));
    flash_range_erase(CFG_OFFSET, FLASH_SECTOR_SIZE);
    flash_range_program(CFG_OFFSET, page, FLASH_PAGE_SIZE);
}

static void cfg_save(void) {
    cfg.magic = CFG_MAGIC;
    cfg.check = cfg_check(&cfg);
    const cfg_t *f = (const cfg_t *)(XIP_BASE + CFG_OFFSET);
    if (memcmp(f, &cfg, sizeof cfg) == 0) return;        // unveraendert: Flash schonen
    int r = flash_safe_execute(cfg_write_flash, &cfg, 1000);
    printf("Schutz gespeichert (%d)\n", r);
}

static void frame_read(uint8_t *f, uint8_t fn, uint16_t addr, uint8_t qty) {
    memset(f, 0, FRAME);
    f[0] = 7; f[1] = 0x30; f[2] = fn; f[3] = addr >> 8; f[4] = addr & 0xFF; f[5] = 0; f[6] = qty;
}

static void frame_write(uint8_t *f, uint16_t addr, const uint16_t *vals, uint8_t n) {
    memset(f, 0, FRAME);
    f[0] = 8 + 2 * n; f[1] = 0x30; f[2] = 0x10; f[3] = addr >> 8; f[4] = addr & 0xFF; f[5] = 0; f[6] = n; f[7] = 2 * n;
    for (uint8_t i = 0; i < n; i++) { f[8 + 2 * i] = vals[i] >> 8; f[9 + 2 * i] = vals[i] & 0xFF; }
}

static bool read_reg(uint16_t addr, uint16_t *val) {
    uint8_t f[FRAME], r[FRAME];
    frame_read(f, 4, addr, 1);
    if (!dx_xfer(f, r, 1200) || (r[2] & 0x80)) return false;
    *val = (uint16_t)(r[4] << 8 | r[5]);
    return true;
}

// ------------------------------------------------------------------------------------------------ Eingangsschutz
static bool run_idle(uint16_t run) { return run == 0 || run == 1 || run == 40 || run == 41; }

static void guard_check(void) {
    if (!cfg.enabled || !dx_ok()) return;
    for (int k = 0; k < 2; k++) {
        uint16_t base = (uint16_t)((k + 1) * 0x100), uin, run;
        if (!read_reg(base + 5, &uin) || !read_reg(base + 55, &run)) continue;
        if (!run_idle(run) && run != 12 && uin >= cfg.limit_mv) {      // 12 = Rueckfrage am Display: kein STOP
            uint8_t f[FRAME], r[FRAME];
            uint16_t sel[3] = { (uint16_t)k, UNLOCK, 0 }, order[1] = { 0 };
            frame_write(f, 0x8002, sel, 3); dx_xfer(f, r, 1200);
            frame_write(f, 0x8003, order, 1); dx_xfer(f, r, 1200);
            printf("Eingang %u mV >= %lu mV -> STOP Kanal %d\n", uin, (unsigned long)cfg.limit_mv, k + 1);
        }
    }
}

// ------------------------------------------------------------------------------------------------ Bluetooth
static hci_con_handle_t con = HCI_CON_HANDLE_INVALID;
static bool notify_on = false, authed = false, kick = false;
static absolute_time_t kick_at;       // Trennung nach abgelehnter Anmeldung (Meldung muss erst ankommen)
static bool kick_armed = false;
static uint8_t in_buf[256];
static uint16_t in_len = 0;
static uint8_t out_buf[512];
static uint16_t out_len = 0;
static bool send_pending = false;
static btstack_context_callback_registration_t send_req;
static btstack_packet_callback_registration_t hci_cb;

static uint8_t adv_data[] = {
    0x02, BLUETOOTH_DATA_TYPE_FLAGS, 0x06,
    // Nordic-UART-Dienst 6E400001-B5A3-F393-E0A9-E50E24DCCA9E (little endian)
    0x11, BLUETOOTH_DATA_TYPE_COMPLETE_LIST_OF_128_BIT_SERVICE_CLASS_UUIDS,
    0x9E, 0xCA, 0xDC, 0x24, 0x0E, 0xE5, 0xA9, 0xE0, 0x93, 0xF3, 0xA3, 0xB5, 0x01, 0x00, 0x40, 0x6E,
};
static uint8_t scan_data[] = {
    0x0F, BLUETOOTH_DATA_TYPE_COMPLETE_LOCAL_NAME, 'C', 'h', 'a', 'r', 'g', 'e', 'D', 'e', 'c', 'k', '-', 'D', 'X', '8',
};

static void session_reset(void) {
    authed = false; notify_on = false; kick = false; kick_armed = false; in_len = 0; out_len = 0; send_pending = false;
}

static void can_send(void *ctx) {
    (void)ctx;
    send_pending = false;
    if (con == HCI_CON_HANDLE_INVALID || !notify_on || out_len == 0) return;
    uint16_t chunk = att_server_get_mtu(con) - 3;
    if (chunk > out_len) chunk = out_len;
    nordic_spp_service_server_send(con, out_buf, chunk);
    memmove(out_buf, out_buf + chunk, out_len - chunk);
    out_len -= chunk;
    if (out_len) { send_pending = true; nordic_spp_service_server_request_can_send_now(&send_req, con); }
    else if (kick) { kick_at = make_timeout_time_ms(500); kick_armed = true; }
}

static void ble_out(const uint8_t *data, uint16_t len) {
    if (con == HCI_CON_HANDLE_INVALID || !notify_on) return;
    if (out_len + len > sizeof out_buf) return;           // App liest nicht mehr: verwerfen
    memcpy(out_buf + out_len, data, len);
    out_len += len;
    if (!send_pending) { send_pending = true; nordic_spp_service_server_request_can_send_now(&send_req, con); }
}

static void packet_handler(uint8_t type, uint16_t channel, uint8_t *packet, uint16_t size) {
    (void)channel;
    if (type == RFCOMM_DATA_PACKET) {                     // Daten von der App (Nordic UART RX)
        if (in_len + size > sizeof in_buf) { in_len = 0; return; }
        memcpy(in_buf + in_len, packet, size);
        in_len += size;
        return;
    }
    if (type != HCI_EVENT_PACKET) return;
    switch (hci_event_packet_get_type(packet)) {
        case BTSTACK_EVENT_STATE:
            if (btstack_event_state_get_state(packet) == HCI_STATE_WORKING) printf("Bluetooth bereit: %s\n", DEVICE_NAME);
            break;
        case HCI_EVENT_DISCONNECTION_COMPLETE:
            con = HCI_CON_HANDLE_INVALID;
            session_reset();
            printf("App getrennt\n");
            break;
        case HCI_EVENT_GATTSERVICE_META:
            switch (hci_event_gattservice_meta_get_subevent_code(packet)) {
                case GATTSERVICE_SUBEVENT_SPP_SERVICE_CONNECTED:
                    con = gattservice_subevent_spp_service_connected_get_con_handle(packet);
                    session_reset();
                    notify_on = true;
                    printf("App verbunden\n");
                    break;
                case GATTSERVICE_SUBEVENT_SPP_SERVICE_DISCONNECTED:
                    notify_on = false;
                    break;
                default:
                    break;
            }
            break;
        default:
            break;
    }
}

static void ble_setup(void) {
    l2cap_init();
    sm_init();
    att_server_init(profile_data, NULL, NULL);
    nordic_spp_service_server_init(&packet_handler);
    send_req.callback = &can_send;

    hci_cb.callback = &packet_handler;
    hci_add_event_handler(&hci_cb);
    att_server_register_packet_handler(&packet_handler);

    bd_addr_t null_addr = { 0 };
    gap_advertisements_set_params(0x0030, 0x0060, 0, 0, null_addr, 0x07, 0x00);   // 30-60 ms
    gap_advertisements_set_data(sizeof adv_data, adv_data);
    gap_scan_response_set_data(sizeof scan_data, scan_data);
    gap_advertisements_enable(1);
    hci_power_control(HCI_POWER_ON);
}

// ------------------------------------------------------------------------------------------------ Sitzung
static void handle_control(const uint8_t *f) {
    uint8_t r[FRAME] = { 0xFF };
    if (f[1] == 'G') {
        cfg.enabled = f[2] != 0;
        uint32_t mv = (uint32_t)(f[3] << 8 | f[4]);
        if (mv >= 5000 && mv <= 60000) cfg.limit_mv = mv;
        cfg_save();
        printf("Schutz: %s, Grenze %lu mV\n", cfg.enabled ? "an" : "aus", (unsigned long)cfg.limit_mv);
        r[1] = 'G'; r[2] = cfg.enabled ? 1 : 0; r[3] = cfg.limit_mv >> 8; r[4] = cfg.limit_mv & 0xFF;
    } else if (f[1] == 'P') {
        r[1] = 'P'; r[2] = 1;
    } else {
        r[1] = '?';
    }
    ble_out(r, FRAME);
}

/** Eingegangene Bytes der App abarbeiten (im Hauptprogramm, nicht im Bluetooth-Rueckruf). */
static void session_poll(void) {
    if (!notify_on || kick) return;
    if (!authed) {
        uint8_t *nl = memchr(in_buf, '\n', in_len);
        if (!nl) return;
        *nl = 0;
        char *line = (char *)in_buf;
        const char *want = "DX8BRIDGE 1 " DX8_TOKEN;
        size_t used = (size_t)(nl - in_buf) + 1;
        if (used > 1 && line[used - 2] == '\r') line[used - 2] = 0;
        if (strcmp(line, want) == 0) {
            authed = true;
            ble_out((const uint8_t *)"OK 1\n", 5);
            printf("App angemeldet\n");
        } else {
            kick = true;
            ble_out((const uint8_t *)"ERR passwort\n", 13);
            printf("Anmeldung abgelehnt\n");
        }
        memmove(in_buf, in_buf + used, in_len - used);
        in_len -= used;
        return;
    }
    while (in_len >= FRAME) {
        uint8_t f[FRAME], r[FRAME];
        memcpy(f, in_buf, FRAME);
        memmove(in_buf, in_buf + FRAME, in_len - FRAME);
        in_len -= FRAME;
        if (f[0] == 0xFF) handle_control(f);
        else if (dx_xfer(f, r, 1200)) ble_out(r, FRAME);
    }
}

// ------------------------------------------------------------------------------------------------ Hauptprogramm
static void led(bool on) {
    static bool state = false;
    if (on != state) { state = on; cyw43_arch_gpio_put(CYW43_WL_GPIO_LED_PIN, on); }
}

int main(void) {
    stdio_init_all();
    printf("\nChargeDeck Bluetooth-Bruecke\n");
    if (cyw43_arch_init()) { printf("cyw43 init fehlgeschlagen\n"); return 1; }
    cfg_load();
    ble_setup();

    dx_init();

    watchdog_enable(8000, true);
    absolute_time_t next_guard = make_timeout_time_ms(1000);
    for (;;) {
        watchdog_update();
        cyw43_arch_poll();
        dx_task();
        session_poll();
        if (kick_armed && time_reached(kick_at) && con != HCI_CON_HANDLE_INVALID) { kick_armed = false; gap_disconnect(con); }
        if (time_reached(next_guard)) {
            next_guard = make_timeout_time_ms(1000);
            guard_check();
        }
        uint32_t ms = to_ms_since_boot(get_absolute_time());
        led(dx_ok() && (!authed || (ms % 1000) < 800));
    }
}
