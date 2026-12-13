#include <string.h>
#include "freertos/FreeRTOS.h"
#include "freertos/task.h"
#include "esp_rom_sys.h"
#include "esp_log.h"
#include "lcd.h"

#define RS   0x01
#define EN   0x04
#define LUZ  0x08

static const char *TAG = "lcd";
static i2c_master_dev_handle_t lcd;
static bool fallo;

static void enviar_nibble(uint8_t nibble, uint8_t rs)
{
    uint8_t b = (nibble & 0xF0) | LUZ | rs;
    uint8_t pulso[3] = { b, b | EN, b };
    for (int intento = 0; intento < 3; intento++) {
        if (i2c_master_transmit(lcd, pulso, sizeof(pulso), 50) == ESP_OK) {
            esp_rom_delay_us(60);
            return;
        }
        esp_rom_delay_us(500);
    }
    fallo = true;
}

static void enviar(uint8_t valor, uint8_t rs)
{
    enviar_nibble(valor & 0xF0, rs);
    enviar_nibble((valor << 4) & 0xF0, rs);
}

static void sincronizar(bool borrar)
{
    enviar_nibble(0x30, 0); vTaskDelay(pdMS_TO_TICKS(5));
    enviar_nibble(0x30, 0); esp_rom_delay_us(200);
    enviar_nibble(0x30, 0); esp_rom_delay_us(200);
    enviar_nibble(0x20, 0); esp_rom_delay_us(200);
    enviar(0x28, 0);
    enviar(0x0C, 0);
    enviar(0x06, 0);
    if (borrar) {
        enviar(0x01, 0);
        vTaskDelay(pdMS_TO_TICKS(3));
    }
}

bool lcd_iniciar(i2c_master_bus_handle_t bus, uint8_t direccion)
{
    i2c_device_config_t cfg = {
        .dev_addr_length = I2C_ADDR_BIT_LEN_7,
        .device_address = direccion,
        .scl_speed_hz = 100000,
    };
    if (i2c_master_bus_add_device(bus, &cfg, &lcd) != ESP_OK) return false;

    vTaskDelay(pdMS_TO_TICKS(50));
    fallo = false;
    sincronizar(true);
    return !fallo;
}

static void a_ascii(const char *texto, char *salida)
{
    int n = 0;
    for (const unsigned char *p = (const unsigned char *)texto; *p && n < 16; p++) {
        if (*p < 0x80) { salida[n++] = (char)*p; continue; }
        if (*p == 0xC3 && p[1]) {
            unsigned char c = *++p;
            const char *de = "\xA1\xA9\xAD\xB3\xBA\xBC\xB1\x81\x89\x8D\x93\x9A\x9C\x91";
            const char *a = "aeiouunAEIOUUN";
            const char *e = strchr(de, c);
            salida[n++] = e ? a[e - de] : '?';
        }
    }
    while (n < 16) salida[n++] = ' ';
    salida[16] = '\0';
}

static void escribir(const char *renglones[2])
{
    char linea[17];
    sincronizar(false);
    for (int r = 0; r < 2; r++) {
        a_ascii(renglones[r], linea);
        enviar(0x80 | (r ? 0x40 : 0x00), 0);
        for (int i = 0; i < 16; i++) enviar((uint8_t)linea[i], RS);
    }
}

void lcd_mostrar(const char *renglon1, const char *renglon2)
{
    if (!lcd) return;
    const char *renglones[2] = { renglon1 ? renglon1 : "", renglon2 ? renglon2 : "" };
    fallo = false;
    escribir(renglones);
    if (fallo) {
        ESP_LOGW(TAG, "Falló el envío a la pantalla; se reinicia y se vuelve a escribir");
        fallo = false;
        sincronizar(true);
        escribir(renglones);
    }
}
