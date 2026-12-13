#include <stdbool.h>
#include <string.h>
#include "freertos/FreeRTOS.h"
#include "freertos/task.h"
#include "driver/gpio.h"
#include "esp_pm.h"
#include "esp_timer.h"
#include "esp_task_wdt.h"
#include "esp_adc/adc_oneshot.h"
#include "esp_adc/adc_cali.h"
#include "esp_adc/adc_cali_scheme.h"
#include "esp_log.h"
#include "nvs_flash.h"
#include "led_strip.h"
#include "nimble/nimble_port.h"
#include "nimble/nimble_port_freertos.h"
#include "host/ble_hs.h"
#include "host/util/util.h"

static const char *TAG = "pulsera";

#define PIN_BOTON_SOS   GPIO_NUM_10
#define PIN_BOTON_BOOT  GPIO_NUM_0
#define PIN_REED        GPIO_NUM_5
#define PIN_BATERIA     GPIO_NUM_3
#define PIN_MOTOR       GPIO_NUM_20
#define PIN_LED         GPIO_NUM_7

#define TICK_MS              50
#define REPOSO_MS            250
#define SOS_PULSACION_MS     3000
#define SOS_DURACION_MS      120000
#define CANCELADO_MS         10000
#define VIBRACION_SOS_MS     600
#define VIBRACION_CORTA_MS   150
#define BATERIA_CADA_MS      5000

#define INTERVALO_NORMAL     800
#define INTERVALO_SOS        160

#define BIT_PUESTA       (1 << 0)
#define BIT_SOS          (1 << 1)
#define BIT_BATERIA_BAJA (1 << 2)
#define BIT_SOS_CANCELADO (1 << 3)

#define BRILLO 24

#define BATERIA_PASO_MV  20

static uint8_t tipo_direccion;
static volatile bool ble_listo = false;
static uint8_t estado_anunciado = 0xFF;
static uint8_t bateria_anunciada = 0xFF;

static led_strip_handle_t led;

#if CONFIG_PM_ENABLE
static esp_pm_lock_handle_t candado_salidas;
#endif

static void anunciar(uint8_t estado, uint8_t bateria)
{
    if (!ble_listo) return;

    ble_gap_adv_stop();

    const char *nombre = CONFIG_SAFEBAND_PULSERA_ID;
    uint8_t datos_fabricante[5] = { 0xFF, 0xFF, 0x01, estado, bateria };

    struct ble_hs_adv_fields campos = {0};
    campos.flags = BLE_HS_ADV_F_DISC_GEN | BLE_HS_ADV_F_BREDR_UNSUP;
    campos.name = (uint8_t *)nombre;
    campos.name_len = strlen(nombre);
    campos.name_is_complete = 1;
    campos.mfg_data = datos_fabricante;
    campos.mfg_data_len = sizeof(datos_fabricante);

    int rc = ble_gap_adv_set_fields(&campos);
    if (rc != 0) {
        ESP_LOGE(TAG, "Error al preparar el anuncio: %d", rc);
        return;
    }

    struct ble_gap_adv_params params = {0};
    params.conn_mode = BLE_GAP_CONN_MODE_NON;
    params.disc_mode = BLE_GAP_DISC_MODE_GEN;
    params.itvl_min = params.itvl_max = (estado & (BIT_SOS | BIT_SOS_CANCELADO)) ? INTERVALO_SOS : INTERVALO_NORMAL;

    rc = ble_gap_adv_start(tipo_direccion, NULL, BLE_HS_FOREVER, &params, NULL, NULL);
    if (rc != 0) {
        ESP_LOGE(TAG, "Error al iniciar el anuncio: %d", rc);
        return;
    }

    if (estado != estado_anunciado)
        ESP_LOGI(TAG, "Anunciando %s | puesta=%d sos=%d bateria_baja=%d bateria=%d mV",
                 nombre,
                 (estado & BIT_PUESTA) != 0,
                 (estado & BIT_SOS) != 0,
                 (estado & BIT_BATERIA_BAJA) != 0,
                 bateria * BATERIA_PASO_MV);
    estado_anunciado = estado;
    bateria_anunciada = bateria;
}

static void al_sincronizar(void)
{
    ble_hs_util_ensure_addr(0);
    ble_hs_id_infer_auto(0, &tipo_direccion);
    ble_listo = true;
    ESP_LOGI(TAG, "Bluetooth listo");
}

static void al_reiniciar(int motivo)
{
    ble_listo = false;
    estado_anunciado = 0xFF;
    bateria_anunciada = 0xFF;
    ESP_LOGW(TAG, "Bluetooth reiniciado, motivo=%d", motivo);
}

static void tarea_ble(void *param)
{
    nimble_port_run();
    nimble_port_freertos_deinit();
}

#if CONFIG_SAFEBAND_MEDIR_BATERIA
static adc_oneshot_unit_handle_t adc;
static adc_cali_handle_t calibracion;
static adc_channel_t canal_bateria;

static void configurar_bateria(void)
{
    adc_unit_t unidad;
    ESP_ERROR_CHECK(adc_oneshot_io_to_channel(PIN_BATERIA, &unidad, &canal_bateria));

    adc_oneshot_unit_init_cfg_t cfg_unidad = { .unit_id = unidad };
    ESP_ERROR_CHECK(adc_oneshot_new_unit(&cfg_unidad, &adc));

    adc_oneshot_chan_cfg_t cfg_canal = { .atten = ADC_ATTEN_DB_12, .bitwidth = ADC_BITWIDTH_DEFAULT };
    ESP_ERROR_CHECK(adc_oneshot_config_channel(adc, canal_bateria, &cfg_canal));

    adc_cali_curve_fitting_config_t cfg_cali = {
        .unit_id = unidad, .chan = canal_bateria, .atten = ADC_ATTEN_DB_12, .bitwidth = ADC_BITWIDTH_DEFAULT,
    };
    ESP_ERROR_CHECK(adc_cali_create_scheme_curve_fitting(&cfg_cali, &calibracion));
}

static int leer_bateria_mv(void)
{
    int suma = 0;
    for (int i = 0; i < 8; i++) {
        int crudo, mv;
        if (adc_oneshot_read(adc, canal_bateria, &crudo) != ESP_OK) return -1;
        if (adc_cali_raw_to_voltage(calibracion, crudo, &mv) != ESP_OK) return -1;
        suma += mv;
    }
    return (suma / 8) * 2;
}
#endif

static void configurar_pines(void)
{
    gpio_config_t entradas = {
        .pin_bit_mask = (1ULL << PIN_BOTON_SOS) | (1ULL << PIN_BOTON_BOOT)
#if CONFIG_SAFEBAND_REED
                      | (1ULL << PIN_REED)
#endif
                      ,
        .mode = GPIO_MODE_INPUT,
        .pull_up_en = GPIO_PULLUP_ENABLE,
    };
    gpio_config(&entradas);

    gpio_config_t motor = {
        .pin_bit_mask = 1ULL << PIN_MOTOR,
        .mode = GPIO_MODE_OUTPUT,
    };
    gpio_config(&motor);
    gpio_set_level(PIN_MOTOR, 0);

    led_strip_config_t cfg_led = {
        .strip_gpio_num = PIN_LED,
        .max_leds = 1,
        .led_model = LED_MODEL_WS2812,
    };
    led_strip_rmt_config_t cfg_rmt = {
        .clk_src = RMT_CLK_SRC_DEFAULT,
        .resolution_hz = 10 * 1000 * 1000,
    };
    ESP_ERROR_CHECK(led_strip_new_rmt_device(&cfg_led, &cfg_rmt, &led));
    led_strip_clear(led);

#if CONFIG_PM_SLP_DISABLE_GPIO

    for (int i = 0; i < 2; i++) {
        gpio_num_t pin = i == 0 ? PIN_MOTOR : PIN_LED;
        gpio_sleep_set_direction(pin, GPIO_MODE_INPUT);
        gpio_sleep_set_pull_mode(pin, GPIO_PULLDOWN_ONLY);
    }
#endif
}

static void color_led(uint8_t r, uint8_t g, uint8_t b)
{
    static uint32_t anterior = 0xFFFFFFFF;
    uint32_t actual = ((uint32_t)r << 16) | ((uint32_t)g << 8) | b;
    if (actual == anterior) return;
    anterior = actual;
    if (actual == 0) {
        led_strip_clear(led);
    } else {
        led_strip_set_pixel(led, 0, r, g, b);
        led_strip_refresh(led);
    }
}
static void mantener_despierta(bool despierta)
{
#if CONFIG_PM_ENABLE
    static bool tomado = false;
    if (despierta == tomado) return;
    tomado = despierta;
    if (despierta) esp_pm_lock_acquire(candado_salidas);
    else           esp_pm_lock_release(candado_salidas);
#endif
}

static void restar(uint32_t *ms, uint32_t transcurrido)
{
    *ms = *ms > transcurrido ? *ms - transcurrido : 0;
}

static void bucle_principal(void)
{
    uint32_t ms_presionado = 0;
    uint32_t ms_sos_restante = 0;
    uint32_t ms_cancelado_restante = 0;
    uint32_t ms_vibracion = 0;
    uint32_t patron_vibracion = 0;
    bool bateria_baja = false;
    uint8_t bateria = 0;
    int64_t ultima_bateria_ms = -BATERIA_CADA_MS;
    int64_t anterior_ms = esp_timer_get_time() / 1000;

    esp_task_wdt_add(NULL);

    while (true) {
        esp_task_wdt_reset();
        int64_t ahora_ms = esp_timer_get_time() / 1000;
        uint32_t transcurrido = (uint32_t)(ahora_ms - anterior_ms);
        anterior_ms = ahora_ms;

        bool presionado = gpio_get_level(PIN_BOTON_SOS) == 0 || gpio_get_level(PIN_BOTON_BOOT) == 0;
        if (presionado) {
            bool antes = ms_presionado >= SOS_PULSACION_MS;
            ms_presionado += transcurrido;
            if (!antes && ms_presionado >= SOS_PULSACION_MS) {
                if (ms_sos_restante > 0) {
                    ms_sos_restante = 0;
                    ms_cancelado_restante = CANCELADO_MS;
                    ms_vibracion = 3 * VIBRACION_CORTA_MS;
                    patron_vibracion = 1;
                    ESP_LOGW(TAG, "SOS cancelado desde la pulsera");
                } else {
                    ms_sos_restante = SOS_DURACION_MS;
                    ms_cancelado_restante = 0;
                    ms_vibracion = VIBRACION_SOS_MS;
                    patron_vibracion = 0;
                    ESP_LOGW(TAG, "¡SOS activado!");
                }
            }
        } else {
            ms_presionado = 0;
        }
        restar(&ms_sos_restante, transcurrido);
        restar(&ms_cancelado_restante, transcurrido);

        bool vibrar = ms_vibracion > 0;
        if (vibrar && patron_vibracion == 1)
            vibrar = ms_vibracion > 2 * VIBRACION_CORTA_MS || ms_vibracion <= VIBRACION_CORTA_MS;
        if (vibrar) mantener_despierta(true);
        gpio_set_level(PIN_MOTOR, vibrar);
        restar(&ms_vibracion, transcurrido);

        bool destello_bateria = false;
        if (ahora_ms - ultima_bateria_ms >= BATERIA_CADA_MS) {
            ultima_bateria_ms = ahora_ms;
#if CONFIG_SAFEBAND_MEDIR_BATERIA
            int mv = leer_bateria_mv();
            if (mv > 0) {
                if (!bateria_baja && mv < CONFIG_SAFEBAND_BATERIA_BAJA_MV) bateria_baja = true;
                else if (bateria_baja && mv > CONFIG_SAFEBAND_BATERIA_BAJA_MV + 100) bateria_baja = false;
                int pasos = (mv + BATERIA_PASO_MV / 2) / BATERIA_PASO_MV;
                bateria = pasos < 1 ? 1 : pasos > 255 ? 255 : pasos;
                ESP_LOGI(TAG, "Batería: %d mV%s", mv, bateria_baja ? " (BAJA)" : "");
            }
#endif
            destello_bateria = bateria_baja;
        }

        uint8_t estado = 0;
#if CONFIG_SAFEBAND_REED
        if (gpio_get_level(PIN_REED) == CONFIG_SAFEBAND_REED_NIVEL_PUESTA) estado |= BIT_PUESTA;
#else
        estado |= BIT_PUESTA;
#endif
        if (ms_sos_restante > 0)       estado |= BIT_SOS;
        if (ms_cancelado_restante > 0) estado |= BIT_SOS_CANCELADO;
        if (bateria_baja)              estado |= BIT_BATERIA_BAJA;

        if (ble_listo && (estado != estado_anunciado || bateria != bateria_anunciada || !ble_gap_adv_active())) {
            if (estado == estado_anunciado && bateria == bateria_anunciada)
                ESP_LOGW(TAG, "El anuncio se había detenido; se reinicia");
            anunciar(estado, bateria);
        }

        bool parpadeo = (ahora_ms / 500) % 2;
        uint8_t r = 0, g = 0, b = 0;
        if (estado & BIT_SOS)                                  b = BRILLO;
        else if (ms_cancelado_restante > CANCELADO_MS - 2000)  g = BRILLO;
        else if (!(estado & BIT_PUESTA))                       r = parpadeo ? BRILLO : 0;
        bool led_encendido = r || g || b;
        if (led_encendido) mantener_despierta(true);
        color_led(r, g, b);

        if (destello_bateria && !led_encendido) {
            mantener_despierta(true);
            color_led(BRILLO, BRILLO / 3, 0);
            vTaskDelay(pdMS_TO_TICKS(100));
            color_led(0, 0, 0);
        }

        bool activo = presionado || ms_sos_restante > 0 || ms_cancelado_restante > 0 || ms_vibracion > 0;
        if (!vibrar && !led_encendido) mantener_despierta(false);
        vTaskDelay(pdMS_TO_TICKS(activo || led_encendido ? TICK_MS : REPOSO_MS));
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

#if CONFIG_PM_ENABLE
    ESP_ERROR_CHECK(esp_pm_lock_create(ESP_PM_NO_LIGHT_SLEEP, 0, "salidas", &candado_salidas));
#endif
#if CONFIG_SAFEBAND_AHORRO_ENERGIA

    esp_pm_config_t ahorro = {
        .max_freq_mhz = CONFIG_ESP_DEFAULT_CPU_FREQ_MHZ,
        .min_freq_mhz = 40,
        .light_sleep_enable = true,
    };
    ESP_ERROR_CHECK(esp_pm_configure(&ahorro));
    ESP_LOGI(TAG, "Ahorro de energía activo: el monitor serie se desconectará mientras duerme");
#endif

    configurar_pines();
#if CONFIG_SAFEBAND_MEDIR_BATERIA
    configurar_bateria();
#endif

    ESP_ERROR_CHECK(nimble_port_init());
    ble_hs_cfg.sync_cb = al_sincronizar;
    ble_hs_cfg.reset_cb = al_reiniciar;
    nimble_port_freertos_init(tarea_ble);

    ESP_LOGI(TAG, "Pulsera %s iniciada (XIAO ESP32-C3)", CONFIG_SAFEBAND_PULSERA_ID);
    bucle_principal();
}
