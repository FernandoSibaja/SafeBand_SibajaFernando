#pragma once
#include <stdbool.h>
#include <stddef.h>
#include "driver/i2c_master.h"

bool pn532_iniciar(i2c_master_bus_handle_t bus);

bool pn532_leer_uid(char *uid_hex, size_t tam);
