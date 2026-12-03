# ChargeDeck Bluetooth-Bruecke: Raspberry Pi Pico 2 W am iCharger DX8 (USB-Host) <-> Bluetooth LE (Nordic UART)
cmake_minimum_required(VERSION 3.13)

set(PICO_BOARD pico2_w CACHE STRING "Board")
include(pico_sdk_import.cmake)

project(dx8pico C CXX ASM)
set(CMAKE_C_STANDARD 11)
pico_sdk_init()

# Passwort der Bruecke: einmalig zufaellig erzeugt, liegt nur lokal (nicht im Repository, siehe .gitignore)
set(SECRET_H "${CMAKE_CURRENT_LIST_DIR}/src/secret.h")
if (NOT EXISTS "${SECRET_H}")
    string(RANDOM LENGTH 12 ALPHABET "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789" TOKEN)
    file(WRITE "${SECRET_H}" "// Passwort der Bluetooth-Bruecke (in ChargeDeck unter Verbindung eintragen). Nicht veroeffentlichen.\n#define DX8_TOKEN \"${TOKEN}\"\n")
    message(STATUS "Neues Passwort der Bruecke erzeugt: ${SECRET_H}")
endif()

add_executable(dx8pico src/main.c src/dx8usb.c)

target_include_directories(dx8pico PRIVATE ${CMAKE_CURRENT_LIST_DIR}/src)
target_compile_definitions(dx8pico PRIVATE
    PICO_DEFAULT_UART_BAUD_RATE=115200
    CYW43_LWIP=0)

target_link_libraries(dx8pico
    pico_stdlib
    hardware_flash
    hardware_watchdog
    pico_flash
    tinyusb_host
    pico_cyw43_arch_none
    pico_btstack_ble
    pico_btstack_cyw43)

pico_btstack_make_gatt_header(dx8pico PRIVATE "${CMAKE_CURRENT_LIST_DIR}/src/dx8.gatt"
    "${PICO_SDK_PATH}/lib/btstack/src/ble/gatt-service")

# Ausgaben nur ueber UART (GP0 TX / GP1 RX, 115200), der USB-Anschluss ist Host fuer den DX8
pico_enable_stdio_uart(dx8pico 1)
pico_enable_stdio_usb(dx8pico 0)

pico_add_extra_outputs(dx8pico)
