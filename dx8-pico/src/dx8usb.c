/* DX8 am USB-Anschluss des Pico (TinyUSB-Host, HID). Getrennt von main.c, weil TinyUSB und BTstack
 * gleichnamige Typen (hid_report_type_t) haben. */
#include <stdio.h>
#include <string.h>
#include "pico/stdlib.h"
#include "tusb.h"
#include "dx8usb.h"

#define FRAME 64
#define DX8_VID 0x0483
#define DX8_PID 0x5751

// ------------------------------------------------------------------------------------------------ DX8 am USB
static volatile bool ok = false;
static uint8_t dx_addr, dx_idx;

#define RXQ 8
static uint8_t rxq[RXQ][FRAME];
static volatile uint8_t rxq_head, rxq_tail;

void tuh_hid_mount_cb(uint8_t dev_addr, uint8_t idx, uint8_t const *desc, uint16_t len) {
    (void)desc; (void)len;
    uint16_t vid = 0, pid = 0;
    tuh_vid_pid_get(dev_addr, &vid, &pid);
    printf("USB-HID %04x:%04x (Adresse %u, Interface %u)\n", vid, pid, dev_addr, idx);
    if (vid != DX8_VID || pid != DX8_PID) return;
    dx_addr = dev_addr; dx_idx = idx;
    rxq_head = rxq_tail = 0;
    ok = true;
    tuh_hid_receive_report(dev_addr, idx);
    printf("DX8 verbunden\n");
}

void tuh_hid_umount_cb(uint8_t dev_addr, uint8_t idx) {
    if (ok && dev_addr == dx_addr && idx == dx_idx) {
        ok = false;
        printf("DX8 getrennt\n");
    }
}

void tuh_hid_report_received_cb(uint8_t dev_addr, uint8_t idx, uint8_t const *report, uint16_t len) {
    if (ok && dev_addr == dx_addr && idx == dx_idx) {
        uint8_t next = (uint8_t)((rxq_head + 1) % RXQ);
        if (next != rxq_tail) {
            memset(rxq[rxq_head], 0, FRAME);
            memcpy(rxq[rxq_head], report, len < FRAME ? len : FRAME);
            rxq_head = next;
        }
    }
    tuh_hid_receive_report(dev_addr, idx);
}

static bool rx_pop(uint8_t *out) {
    if (rxq_tail == rxq_head) return false;
    memcpy(out, rxq[rxq_tail], FRAME);
    rxq_tail = (uint8_t)((rxq_tail + 1) % RXQ);
    return true;
}

/** Passt die Antwort zur Anfrage? (wie response_matches in dx8bridge.py) */
static bool response_matches(const uint8_t *req, const uint8_t *resp) {
    if (resp[1] != 0x30) return false;
    uint8_t fn = req[2];
    if (fn == 3 || fn == 4) return (resp[2] == fn && resp[3] == req[6] * 2) || resp[2] == (fn | 0x80);
    if (fn == 0x10) return resp[2] == 0x10 || resp[2] == 0x90;
    return resp[2] == fn || resp[2] == (fn | 0x80);
}

static uint8_t tx_report[FRAME];

static bool dx_send(const uint8_t *frame) {
    memcpy(tx_report, frame, FRAME);
    absolute_time_t end = make_timeout_time_ms(300);
    while (ok && !tuh_hid_send_ready(dx_addr, dx_idx) && !time_reached(end)) tuh_task();
    if (!ok) return false;
    if (tuh_hid_send_report(dx_addr, dx_idx, 0, tx_report, FRAME)) return true;
    // Ohne OUT-Endpunkt: SET_REPORT ueber den Steuerkanal
    return tuh_hid_set_report(dx_addr, dx_idx, 0, HID_REPORT_TYPE_OUTPUT, tx_report, FRAME);
}

/** Frame an den Lader, passende Antwort nach resp; false bei Timeout oder ohne DX8. */
bool dx_xfer(const uint8_t *frame, uint8_t *resp, uint32_t timeout_ms) {
    if (!ok) return false;
    // alte bzw. LogView-Frames verwerfen
    absolute_time_t drain = make_timeout_time_ms(5);
    while (!time_reached(drain)) { tuh_task(); while (rx_pop(resp)) { } }
    if (!dx_send(frame)) return false;
    absolute_time_t end = make_timeout_time_ms(timeout_ms);
    while (ok && !time_reached(end)) {
        tuh_task();
        while (rx_pop(resp)) if (response_matches(frame, resp)) return true;
    }
    return false;
}


bool dx_ok(void) { return ok; }

void dx_task(void) { tuh_task(); }

void dx_init(void) {
    tusb_rhport_init_t host = { .role = TUSB_ROLE_HOST, .speed = TUSB_SPEED_AUTO };
    tusb_init(0, &host);
}
