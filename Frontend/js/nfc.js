// ============================================================
// "Leer de la terminal": en lugar de copiar el número de una tarjeta o sticker NFC, se toca este botón
// y se acerca la tarjeta a la terminal de recogida; la página pregunta cada segundo (hasta 30 s) a
// GET /api/terminal/ultima y pone el UID en el campo. Lo usan "Autorizados" (tarjetas) y "Pulseras" (stickers).
// ============================================================

import { api } from "./api.js";
import { el } from "./ui.js";

const ESPERA_MS = 30000;

export function botonLeerTerminal(input) {
    const estado = el("span", { class: "ayuda-campo", role: "status" });
    let temporizador = null;

    const boton = el("button", { type: "button", class: "boton boton-sutil", onclick: iniciar }, "Leer de la terminal");

    function iniciar() {
        clearInterval(temporizador);
        const desde = Date.now();
        boton.disabled = true;
        estado.textContent = "Acerca la tarjeta o el sticker a la terminal…";
        temporizador = setInterval(async () => {
            if (!input.isConnected || Date.now() - desde > ESPERA_MS) {
                terminar(input.isConnected ? "No se leyó nada. Revisa que la terminal esté encendida y vuelve a intentar." : "");
                return;
            }
            try {
                const u = await api("/api/terminal/ultima");
                if (u && new Date(u.hora).getTime() >= desde - 2000) {
                    input.value = u.uid;
                    input.dispatchEvent(new Event("input"));
                    terminar(`Leído en la terminal ${u.terminal}.`);
                }
            } catch { /* se reintenta en la siguiente vuelta */ }
        }, 1000);
    }

    function terminar(texto) {
        clearInterval(temporizador);
        boton.disabled = false;
        estado.textContent = texto;
    }

    return el("div", { class: "busqueda-acciones", style: "margin:6px 0 0" }, boton, estado);
}
