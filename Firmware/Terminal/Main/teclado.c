#include "driver/gpio.h"
#include "esp_rom_sys.h"
#include "teclado.h"

static const int filas[4] = { CONFIG_PIN_FILA1, CONFIG_PIN_FILA2, CONFIG_PIN_FILA3, CONFIG_PIN_FILA4 };
static const int columnas[3] = { CONFIG_PIN_COL1, CONFIG_PIN_COL2, CONFIG_PIN_COL3 };
static const char teclas[4][3] = { { '1', '2', '3' }, { '4', '5', '6' }, { '7', '8', '9' }, { '*', '0', '#' } };

void teclado_iniciar(void)
{
    for (int f = 0; f < 4; f++) {
        gpio_reset_pin(filas[f]);
        gpio_set_direction(filas[f], GPIO_MODE_OUTPUT_OD);
        gpio_set_level(filas[f], 1);
    }
    for (int c = 0; c < 3; c++) {
        gpio_reset_pin(columnas[c]);
        gpio_set_direction(columnas[c], GPIO_MODE_INPUT);
        gpio_set_pull_mode(columnas[c], GPIO_PULLUP_ONLY);
    }
}

static char barrer(void)
{
    char tecla = 0;
    for (int f = 0; f < 4 && !tecla; f++) {
        gpio_set_level(filas[f], 0);
        esp_rom_delay_us(10);
        for (int c = 0; c < 3; c++)
            if (gpio_get_level(columnas[c]) == 0) { tecla = teclas[f][c]; break; }
        gpio_set_level(filas[f], 1);
    }
    return tecla;
}

char teclado_leer(void)
{

    static char anterior = 0, entregada = 0;
    char actual = barrer();
    char resultado = 0;
    if (actual == anterior && actual != entregada) {
        entregada = actual;
        resultado = actual;
    }
    anterior = actual;
    return resultado;
}
