#ifndef DX8USB_H
#define DX8USB_H
#include <stdbool.h>
#include <stdint.h>

void dx_init(void);
/** USB abarbeiten (im Hauptprogramm regelmaessig aufrufen). */
void dx_task(void);
/** DX8 am USB erkannt? */
bool dx_ok(void);
/** 64-Byte-Frame an den Lader, passende Antwort nach resp; false bei Timeout oder ohne DX8. */
bool dx_xfer(const uint8_t *frame, uint8_t *resp, uint32_t timeout_ms);
#endif
