idf_component_register(
    SRCS "main.c" "pn532.c" "lcd.c" "teclado.c"
    INCLUDE_DIRS "."
    PRIV_REQUIRES nvs_flash esp_wifi esp_event esp_netif esp_http_client esp_timer mbedtls esp_driver_i2c esp_driver_gpio
)
