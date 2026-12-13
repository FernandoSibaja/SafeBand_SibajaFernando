#pragma once
#include <stdbool.h>
#include <stdint.h>
#include "driver/i2c_master.h"

bool lcd_iniciar(i2c_master_bus_handle_t bus, uint8_t direccion);

void lcd_mostrar(const char *renglon1, const char *renglon2);
