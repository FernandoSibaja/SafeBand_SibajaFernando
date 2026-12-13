#include <stdio.h>
#include <string.h>
#include "freertos/FreeRTOS.h"
#include "freertos/task.h"
#include "freertos/event_groups.h"
#include "driver/gpio.h"
#include "driver/i2c_master.h"
#include "esp_log.h"
#include "esp_event.h"
#include "esp_netif.h"
#include "esp_wifi.h"
#include "esp_http_client.h"
#include "esp_crt_bundle.h"
#include "esp_timer.h"
#include "nvs_flash.h"
#include "pn532.h"
#include "lcd.h"
#include "teclado.h"
#include "led_strip.h"

static const char *TAG = "terminal";

#define ESPERA_PASO_MS     20000
#define MENSAJE_MS         3500
#define MISMA_ETIQUETA_MS  3000
#define UID_MAX            24

static EventGroupHandle_t eventos_wifi;
#define WIFI_CONECTADO BIT0

static void al_evento_wifi(void *arg, esp_event_base_t base, int32_t id, void *datos)
{
    if (base == WIFI_EVENT && id == WIFI_EVENT_STA_START) {
        esp_wifi_connect();
    } else if (base == WIFI_EVENT && id == WIFI_EVENT_STA_DISCONNECTED) {
        xEventGroupClearBits(eventos_wifi, WIFI_CONECTADO);
        ESP_LOGW(TAG, "WiFi desconectado. Reintentando...");
        esp_wifi_connect();
    } else if (base == IP_EVENT && id == IP_EVENT_STA_GOT_IP) {
        ip_event_got_ip_t *ev = (ip_event_got_ip_t *)datos;
        ESP_LOGI(TAG, "WiFi conectado, IP " IPSTR, IP2STR(&ev->ip_info.ip));
        xEventGroupSetBits(eventos_wifi, WIFI_CONECTADO);
    }
}

static void wifi_iniciar(void)
{
    ESP_ERROR_CHECK(esp_netif_init());
    ESP_ERROR_CHECK(esp_event_loop_create_default());
    esp_netif_create_default_wifi_sta();
    wifi_init_config_t cfg = WIFI_INIT_CONFIG_DEFAULT();
    ESP_ERROR_CHECK(esp_wifi_init(&cfg));
    ESP_ERROR_CHECK(esp_event_handler_register(WIFI_EVENT, ESP_EVENT_ANY_ID, al_evento_wifi, NULL));
    ESP_ERROR_CHECK(esp_event_handler_register(IP_EVENT, IP_EVENT_STA_GOT_IP, al_evento_wifi, NULL));

    wifi_config_t wc = {0};
    strlcpy((char *)wc.sta.ssid, CONFIG_TERMINAL_WIFI_SSID, sizeof(wc.sta.ssid));
    strlcpy((char *)wc.sta.password, CONFIG_TERMINAL_WIFI_PASSWORD, sizeof(wc.sta.password));
    wc.sta.threshold.authmode = strlen(CONFIG_TERMINAL_WIFI_PASSWORD) ? WIFI_AUTH_WPA2_PSK : WIFI_AUTH_OPEN;
    ESP_ERROR_CHECK(esp_wifi_set_mode(WIFI_MODE_STA));
    ESP_ERROR_CHECK(esp_wifi_set_config(WIFI_IF_STA, &wc));
    ESP_ERROR_CHECK(esp_wifi_start());
}

static char respuesta[512];
static int largo_respuesta;

static esp_err_t al_evento_http(esp_http_client_event_t *ev)
{
    if (ev->event_id == HTTP_EVENT_ON_DATA) {
        int cabe = (int)sizeof(respuesta) - 1 - largo_respuesta;
        int n = ev->data_len < cabe ? ev->data_len : cabe;
        if (n > 0) { memcpy(respuesta + largo_respuesta, ev->data, n); largo_respuesta += n; }
    }
    return ESP_OK;
}

static esp_http_client_handle_t cliente = NULL;

static int post(const char *ruta, const char *json)
{
    if (!(xEventGroupGetBits(eventos_wifi) & WIFI_CONECTADO)) return -1;
    char url[160];
    snprintf(url, sizeof(url), "%s%s", CONFIG_TERMINAL_API_URL, ruta);
    if (cliente == NULL) {
        esp_http_client_config_t cfg = {
            .url = url,
            .method = HTTP_METHOD_POST,
            .timeout_ms = 10000,
            .event_handler = al_evento_http,
            .keep_alive_enable = true,
            .crt_bundle_attach = esp_crt_bundle_attach,
        };
        cliente = esp_http_client_init(&cfg);
        esp_http_client_set_header(cliente, "Content-Type", "application/json");
        esp_http_client_set_header(cliente, "X-Clave-Terminal", CONFIG_TERMINAL_CLAVE);
    } else {
        esp_http_client_set_url(cliente, url);
    }
    largo_respuesta = 0;
    respuesta[0] = '\0';
    esp_http_client_set_post_field(cliente, json, strlen(json));
    esp_err_t err = esp_http_client_perform(cliente);
    respuesta[largo_respuesta] = '\0';
    if (err != ESP_OK) {
        ESP_LOGE(TAG, "No se pudo llamar a %s: %s", ruta, esp_err_to_name(err));
        esp_http_client_cleanup(cliente);
        cliente = NULL;
        return -1;
    }
    int estado = esp_http_client_get_status_code(cliente);
    ESP_LOGI(TAG, "%s → HTTP %d %s", ruta, estado, respuesta);
    return estado;
}

static bool texto_json(const char *json, const char *clave, char *destino, size_t tam)
{
    char patron[40];
    snprintf(patron, sizeof(patron), "\"%s\":\"", clave);
    const char *p = strstr(json, patron);
    if (!p) return false;
    p += strlen(patron);
    size_t n = 0;
    while (*p && *p != '"' && n + 1 < tam) {
        if (*p == '\\' && p[1] == 'u' && p[2] && p[3] && p[4] && p[5]) {
            unsigned codigo = 0;
            sscanf(p + 2, "%4x", &codigo);
            const char *de = "\xE1\xE9\xED\xF3\xFA\xFC\xF1\xC1\xC9\xCD\xD3\xDA\xDC\xD1";
            const char *a = "aeiouunAEIOUUN";
            const char *e = codigo < 0x100 ? strchr(de, (int)codigo) : NULL;
            destino[n++] = (e && codigo) ? a[e - de] : '?';
            p += 6;
        } else if (*p == '\\' && p[1]) {
            destino[n++] = p[1];
            p += 2;
        } else {
            destino[n++] = *p++;
        }
    }
    destino[n] = '\0';
    return true;
}

static led_strip_handle_t led;

#define AZUL      0, 0, 255
#define AMBAR     255, 110, 0
#define MORADO    170, 0, 255
#define BLANCO    255, 255, 255
#define VERDE     0, 255, 0
#define ROJO      255, 0, 0
#define APAGADO   0, 0, 0

static void color(uint8_t r, uint8_t g, uint8_t b)
{
    if (!led) return;
    if (!r && !g && !b) { led_strip_clear(led); return; }
    led_strip_set_pixel(led, 0, r * CONFIG_LED_BRILLO / 255, g * CONFIG_LED_BRILLO / 255, b * CONFIG_LED_BRILLO / 255);
    led_strip_refresh(led);
}

static void salidas_iniciar(void)
{
    led_strip_config_t cfg_led = {
        .strip_gpio_num = CONFIG_PIN_LED_RGB,
        .max_leds = 1,
        .led_model = LED_MODEL_WS2812,
    };
    led_strip_rmt_config_t cfg_rmt = {
        .clk_src = RMT_CLK_SRC_DEFAULT,
        .resolution_hz = 10 * 1000 * 1000,
    };
    if (led_strip_new_rmt_device(&cfg_led, &cfg_rmt, &led) != ESP_OK) {
        ESP_LOGE(TAG, "No se pudo iniciar el LED RGB");
        led = NULL;
    }
    color(APAGADO);

    if (CONFIG_PIN_BUZZER >= 0) {
        gpio_reset_pin(CONFIG_PIN_BUZZER);
        gpio_set_direction(CONFIG_PIN_BUZZER, GPIO_MODE_OUTPUT);
        gpio_set_level(CONFIG_PIN_BUZZER, 0);
    }
}

static void pitido(int ms)
{
    if (CONFIG_PIN_BUZZER < 0) return;
    gpio_set_level(CONFIG_PIN_BUZZER, 1);
    vTaskDelay(pdMS_TO_TICKS(ms));
    gpio_set_level(CONFIG_PIN_BUZZER, 0);
}

static void resultado(bool ok, const char *r1, const char *r2)
{
    lcd_mostrar(r1, r2);
    if (ok) {
        color(VERDE);
        pitido(400);
    } else {
        for (int i = 0; i < 3; i++) {
            color(ROJO);
            if (CONFIG_PIN_BUZZER >= 0) pitido(150); else vTaskDelay(pdMS_TO_TICKS(150));
            color(APAGADO);
            vTaskDelay(pdMS_TO_TICKS(120));
        }
        color(ROJO);
    }
    vTaskDelay(pdMS_TO_TICKS(MENSAJE_MS));
    color(APAGADO);
}

static void mostrar_rechazo(int estado)
{
    char error[200] = "";
    texto_json(respuesta, "error", error, sizeof(error));
    ESP_LOGW(TAG, "Rechazado (%d): %s", estado, error);

    if (estado < 0)                              resultado(false, "Sin conexion", "Intente de nuevo");
    else if (estado == 401)                      resultado(false, "Terminal sin", "permiso (clave)");
    else if (estado == 409)                      resultado(false, "Ya se entrego", "hoy");
    else if (estado == 423)                      resultado(false, "PIN bloqueado", "Avise en direcc.");
    else if (strstr(error, "bloqueado"))         resultado(false, "PIN incorrecto", "PIN bloqueado");
    else if (strstr(error, "PIN incorrecto")) {
        const char *q = strstr(error, "Queda");
        char r2[17] = "";
        if (q) strlcpy(r2, q, sizeof(r2));
        char *punto = strchr(r2, '.');
        if (punto) *punto = '\0';
        resultado(false, "PIN incorrecto", r2);
    }
    else if (strstr(error, "autorizada"))        resultado(false, "NO AUTORIZADA", "No lo entregue");
    else if (strstr(error, "Tarjeta"))           resultado(false, "Tarjeta no", "registrada");
    else if (strstr(error, "Pulsera"))           resultado(false, "Pulsera no", "registrada");
    else {
        char r1[17] = "", r2[17] = "";
        strlcpy(r1, error, sizeof(r1));
        if (strlen(error) > 16) strlcpy(r2, error + 16, sizeof(r2));
        resultado(false, r1[0] ? r1 : "Error", r2);
    }
}

typedef enum { ESPERA_TARJETA, ESCRIBE_PIN, ESPERA_PULSERA } paso_t;

static int64_t ahora_ms(void) { return esp_timer_get_time() / 1000; }

static bool etiqueta_nueva(char *uid)
{
    static char ultimo[UID_MAX] = "";
    static int64_t hora_ultimo = 0;
    if (!pn532_leer_uid(uid, UID_MAX)) return false;
    bool repetida = strcmp(uid, ultimo) == 0 && ahora_ms() - hora_ultimo < MISMA_ETIQUETA_MS;
    strlcpy(ultimo, uid, sizeof(ultimo));
    hora_ultimo = ahora_ms();
    return !repetida;
}

static void pantalla_pin(const char *nombre, int digitos)
{
    char r1[40], r2[17];
    snprintf(r1, sizeof(r1), "Hola, %s", nombre);
    snprintf(r2, sizeof(r2), "PIN: %.*s", digitos, "****");
    lcd_mostrar(r1, r2);
}

static void bucle(void)
{
    paso_t paso = ESPERA_TARJETA;
    char tarjeta[UID_MAX] = "", uid[UID_MAX], pin[5] = "", nombre[48] = "";
    char json[200];
    int64_t inicio_paso = 0, ultima_nfc = 0;
    bool redibujar = true;

    while (true) {
        if (paso != ESPERA_TARJETA && ahora_ms() - inicio_paso > ESPERA_PASO_MS) {
            lcd_mostrar("Tiempo agotado", "");
            vTaskDelay(pdMS_TO_TICKS(1500));
            paso = ESPERA_TARJETA;
            redibujar = true;
        }
        if (redibujar) {
            if (paso == ESPERA_TARJETA) { lcd_mostrar("Acerque tarjeta", "de quien recoge"); color(AZUL); }
            if (paso == ESPERA_PULSERA) { lcd_mostrar("Acerque pulsera", "del nino"); color(MORADO); }
            redibujar = false;
        }

        if (paso == ESCRIBE_PIN) {
            char tecla = teclado_leer();
            if (tecla) ESP_LOGI(TAG, "Tecla %c", tecla);
            if (tecla >= '0' && tecla <= '9' && strlen(pin) < 4) {
                size_t n = strlen(pin);
                pin[n] = tecla;
                pin[n + 1] = '\0';
                inicio_paso = ahora_ms();
                pantalla_pin(nombre, strlen(pin));
                if (strlen(pin) == 4) { paso = ESPERA_PULSERA; inicio_paso = ahora_ms(); vTaskDelay(pdMS_TO_TICKS(300)); redibujar = true; }
            } else if (tecla == '*') {
                if (pin[0] == '\0') { paso = ESPERA_TARJETA; redibujar = true; }
                else { pin[strlen(pin) - 1] = '\0'; pantalla_pin(nombre, strlen(pin)); }
            }
            vTaskDelay(pdMS_TO_TICKS(20));
            continue;
        }

        if (ahora_ms() - ultima_nfc < 300 || !etiqueta_nueva(uid)) {
            if (ahora_ms() - ultima_nfc >= 300) ultima_nfc = ahora_ms();
            vTaskDelay(pdMS_TO_TICKS(20));
            continue;
        }
        ultima_nfc = ahora_ms();
        ESP_LOGI(TAG, "Etiqueta %s", uid);

        if (paso == ESPERA_TARJETA) {
            lcd_mostrar("Leyendo...", "");
            color(BLANCO);
            snprintf(json, sizeof(json), "{\"terminal\":\"%s\",\"uid\":\"%s\"}", CONFIG_TERMINAL_ID, uid);
            int estado = post("/api/terminal/leida", json);
            if (estado != 200) { mostrar_rechazo(estado); redibujar = true; continue; }

            if (strstr(respuesta, "\"tipo\":\"Persona\"")) {
                if (strstr(respuesta, "\"bloqueada\":true")) { resultado(false, "PIN bloqueado", "Avise en direcc."); redibujar = true; continue; }
                texto_json(respuesta, "nombre", nombre, sizeof(nombre));
                char *espacio = strchr(nombre, ' ');
                if (espacio) *espacio = '\0';
                strlcpy(tarjeta, uid, sizeof(tarjeta));
                pin[0] = '\0';
                paso = ESCRIBE_PIN;
                inicio_paso = ahora_ms();
                pantalla_pin(nombre, 0);
                color(AMBAR);
            } else if (strstr(respuesta, "\"tipo\":\"Pulsera\"")) {

                if (strstr(respuesta, "\"nombre\":null")) resultado(true, "Pulsera libre", "Asignela en web");
                else                                      resultado(false, "Primero acerque", "la tarjeta");
                redibujar = true;
            } else {
                resultado(false, "Tarjeta no", "registrada");
                redibujar = true;
            }
        } else if (paso == ESPERA_PULSERA) {
            if (strcmp(uid, tarjeta) == 0) continue;
            lcd_mostrar("Validando...", "");
            color(BLANCO);
            snprintf(json, sizeof(json), "{\"terminal\":\"%s\",\"tarjeta\":\"%s\",\"pin\":\"%s\",\"pulsera\":\"%s\"}",
                     CONFIG_TERMINAL_ID, tarjeta, pin, uid);
            int estado = post("/api/terminal/recogida", json);
            memset(pin, 0, sizeof(pin));
            if (estado == 201) {
                char alumno[48] = "";
                texto_json(respuesta, "alumno", alumno, sizeof(alumno));
                resultado(true, "ENTREGADO", alumno);
            } else {
                mostrar_rechazo(estado);
            }
            paso = ESPERA_TARJETA;
            redibujar = true;
        }
    }
}

void app_main(void)
{
    esp_err_t err = nvs_flash_init();
    if (err == ESP_ERR_NVS_NO_FREE_PAGES || err == ESP_ERR_NVS_NEW_VERSION_FOUND) {
        ESP_ERROR_CHECK(nvs_flash_erase());
        err = nvs_flash_init();
    }
    ESP_ERROR_CHECK(err);
    eventos_wifi = xEventGroupCreate();
    salidas_iniciar();
    teclado_iniciar();

    i2c_master_bus_config_t bus_cfg = {
        .i2c_port = -1,
        .sda_io_num = CONFIG_PIN_SDA,
        .scl_io_num = CONFIG_PIN_SCL,
        .clk_source = I2C_CLK_SRC_DEFAULT,
        .glitch_ignore_cnt = 7,
        .flags.enable_internal_pullup = true,
    };
    i2c_master_bus_handle_t bus;
    ESP_ERROR_CHECK(i2c_new_master_bus(&bus_cfg, &bus));

    for (uint8_t d = 0x08; d < 0x78; d++)
        if (i2c_master_probe(bus, d, 50) == ESP_OK) ESP_LOGI(TAG, "Dispositivo I2C en 0x%02X", d);

    if (!lcd_iniciar(bus, CONFIG_LCD_DIRECCION)) ESP_LOGE(TAG, "No se pudo iniciar la pantalla");
    lcd_mostrar("SafeBand", "Iniciando...");
    color(BLANCO);

    bool lector = pn532_iniciar(bus);
    if (!lector) {
        lcd_mostrar("Lector NFC no", "responde");
        color(ROJO);
        while (true) vTaskDelay(pdMS_TO_TICKS(1000));
    }

    ESP_LOGI(TAG, "Terminal %s | API: %s", CONFIG_TERMINAL_ID, CONFIG_TERMINAL_API_URL);
    if (strlen(CONFIG_TERMINAL_CLAVE) == 0) ESP_LOGW(TAG, "Falta la clave de la terminal en menuconfig: la API la rechazará");
    lcd_mostrar("SafeBand", "Conectando WiFi");
    wifi_iniciar();
    xEventGroupWaitBits(eventos_wifi, WIFI_CONECTADO, pdFALSE, pdTRUE, portMAX_DELAY);

    bucle();
}
