#include <stdio.h>
#include <string.h>
#include "freertos/FreeRTOS.h"
#include "freertos/task.h"
#include "esp_log.h"
#include "pn532.h"

static const char *TAG = "pn532";

#define DIRECCION_PN532   0x24
#define CMD_FIRMWARE      0x02
#define CMD_SAM           0x14
#define CMD_RF_CONFIG     0x32
#define CMD_LISTAR        0x4A

static i2c_master_dev_handle_t pn532;

static bool escribir_comando(const uint8_t *cmd, uint8_t largo)
{
    uint8_t trama[64];
    uint8_t len = largo + 1;
    int i = 0;
    trama[i++] = 0x00;
    trama[i++] = 0x00;
    trama[i++] = 0xFF;
    trama[i++] = len;
    trama[i++] = (uint8_t)(~len + 1);
    trama[i++] = 0xD4;
    uint8_t suma = 0xD4;
    for (int k = 0; k < largo; k++) { trama[i++] = cmd[k]; suma += cmd[k]; }
    trama[i++] = (uint8_t)(~suma + 1);
    trama[i++] = 0x00;
    return i2c_master_transmit(pn532, trama, i, 100) == ESP_OK;
}

static bool leer_listo(uint8_t *destino, size_t tam, int espera_ms)
{
    uint8_t buf[64];
    if (tam + 1 > sizeof(buf)) return false;
    for (int t = 0; t <= espera_ms; t += 10) {
        if (i2c_master_receive(pn532, buf, tam + 1, 100) == ESP_OK && buf[0] == 0x01) {
            memcpy(destino, buf + 1, tam);
            return true;
        }
        vTaskDelay(pdMS_TO_TICKS(10));
    }
    return false;
}

static int comando(const uint8_t *cmd, uint8_t largo, uint8_t *resp, int max, int espera_ms)
{
    static const uint8_t ACK[6] = { 0x00, 0x00, 0xFF, 0x00, 0xFF, 0x00 };
    uint8_t ack[6];
    if (!escribir_comando(cmd, largo)) return -1;
    if (!leer_listo(ack, 6, 50) || memcmp(ack, ACK, 6) != 0) return -1;

    uint8_t t[40];
    if (!leer_listo(t, sizeof(t) - 1, espera_ms)) return -1;

    if (t[0] != 0x00 || t[1] != 0x00 || t[2] != 0xFF) return -1;
    int len = t[3];
    if ((uint8_t)(t[3] + t[4]) != 0 || len < 2 || t[5] != 0xD5 || t[6] != cmd[0] + 1) return -1;
    int n = len - 2;
    if (n > max || 7 + n > (int)sizeof(t) - 1) return -1;
    memcpy(resp, t + 7, n);
    return n;
}

bool pn532_iniciar(i2c_master_bus_handle_t bus)
{
    i2c_device_config_t cfg = {
        .dev_addr_length = I2C_ADDR_BIT_LEN_7,
        .device_address = DIRECCION_PN532,
        .scl_speed_hz = 100000,
    };
    if (i2c_master_bus_add_device(bus, &cfg, &pn532) != ESP_OK) return false;

    uint8_t resp[8];
    const uint8_t version[] = { CMD_FIRMWARE };

    int n = -1;
    for (int i = 0; i < 3 && n < 4; i++) n = comando(version, sizeof(version), resp, sizeof(resp), 200);
    if (n < 4) {
        ESP_LOGE(TAG, "No responde el PN532. Revisa los cables y que los switches estén en I2C (1 = ON, 2 = OFF)");
        return false;
    }
    ESP_LOGI(TAG, "PN532 encontrado (chip PN5%02x, firmware %d.%d)", resp[0], resp[1], resp[2]);

    const uint8_t sam[] = { CMD_SAM, 0x01, 0x14, 0x01 };
    const uint8_t reintentos[] = { CMD_RF_CONFIG, 0x05, 0xFF, 0x01, 0x02 };
    return comando(sam, sizeof(sam), resp, sizeof(resp), 200) >= 0
        && comando(reintentos, sizeof(reintentos), resp, sizeof(resp), 200) >= 0;
}

bool pn532_leer_uid(char *uid_hex, size_t tam)
{
    const uint8_t listar[] = { CMD_LISTAR, 0x01, 0x00 };
    uint8_t r[32];
    int n = comando(listar, sizeof(listar), r, sizeof(r), 300);

    if (n < 6 || r[0] == 0) return false;
    int largo = r[5];
    if (largo < 4 || largo > 10 || 6 + largo > n || (size_t)(largo * 2 + 1) > tam) return false;
    for (int i = 0; i < largo; i++) sprintf(uid_hex + i * 2, "%02X", r[6 + i]);
    return true;
}
