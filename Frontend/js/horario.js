// ============================================================
// Horario de un alumno (lunes a viernes) → GET/PUT /api/alumnos/{id}/horario
// Lo usan "Mis hijos" (el padre lo captura), "Mi grupo" (el maestro) y "Alumnos" (el administrador).
// Un día vacío = horario normal de la escuela. Aplica de inmediato: de él dependen las alertas de
// sin señal y a qué hora se libera sola una pulsera del día.
// ============================================================

import { api } from "./api.js";
import { el, avisoBreve, crearCajon } from "./ui.js";

/** "17:30" → "5:30 p. m." */
export function horaCorta(hhmm) {
    const [h, m] = hhmm.split(":").map(Number);
    const d = new Date();
    d.setHours(h, m, 0, 0);
    return d.toLocaleTimeString("es-MX", { hour: "numeric", minute: "2-digit" });
}

/** Etiqueta "Hoy: 6:30 a. m. – 5:30 p. m." si hoy tiene horario distinto al normal (si no, null). */
export function etiquetaHorario(h) {
    if (!h?.especial) return null;
    return el("span", { class: "etiqueta azul", title: "Hoy tiene un horario distinto al normal" },
        `Hoy: ${horaCorta(h.entrada)} – ${horaCorta(h.salida)}`);
}

/** Abre el panel para ver y cambiar el horario de la semana. alGuardar() se llama al guardar. */
export async function abrirHorario(alumnoId, { alGuardar } = {}) {
    let datos;
    try {
        datos = await api(`/api/alumnos/${alumnoId}/horario`);
    } catch (e) {
        avisoBreve(e.message);
        return;
    }
    const esc = datos.escuela;

    const dias = datos.dias.map((d) => {
        const entrada = el("input", { type: "time", id: `h-e-${d.dia}`, min: esc.abre, max: esc.cierra, value: d.entrada ?? "", "aria-label": `${d.nombre}, entrada` });
        const salida = el("input", { type: "time", id: `h-s-${d.dia}`, min: esc.abre, max: esc.cierra, value: d.salida ?? "", "aria-label": `${d.nombre}, salida` });
        const nodo = el("div", { class: "horario-dia" },
            el("span", { class: "horario-nombre" }, d.nombre),
            entrada,
            salida,
            el("button", {
                type: "button", class: "boton boton-enlace", "aria-label": `${d.nombre}: horario normal`,
                onclick: () => { entrada.value = ""; salida.value = ""; },
            }, "Normal"),
            d.cambiadoPor && el("p", { class: "ayuda-campo horario-quien" },
                `Último cambio: ${d.cambiadoPor}, ${new Date(d.cambiadoEn).toLocaleString("es-MX", { dateStyle: "medium", timeStyle: "short" })}`));
        return { dia: d.dia, entrada, salida, nodo };
    });

    const avisoForm = el("div", { class: "aviso aviso-error", role: "alert", hidden: true });
    const botonGuardar = el("button", { type: "submit", class: "boton boton-primario" }, "Guardar horario");

    const { cerrar } = crearCajon({
        titulo: `Horario de ${datos.alumno}`,
        subtitulo: "Solo llena los días que entra antes o sale más tarde. Aplica de inmediato.",
        contenido: [
            avisoForm,
            el("p", { class: "aviso aviso-info" },
                "Horario normal: ", el("strong", {}, `${horaCorta(esc.entrada)} a ${horaCorta(esc.salida)}`), ". ",
                `La escuela está abierta de ${horaCorta(esc.abre)} a ${horaCorta(esc.cierra)}. `,
                "Una hora vacía usa la normal."),
            el("div", { class: "horario-semana" },
                el("div", { class: "horario-dia horario-titulos", "aria-hidden": "true" },
                    el("span", {}), el("span", {}, "Entrada"), el("span", {}, "Salida"), el("span", {})),
                dias.map((d) => d.nodo)),
            el("p", { class: "ayuda-campo" },
                "En este horario se vigila su pulsera: si deja de detectarse, se avisa a la escuela y a la familia."),
        ],
        pie: el("div", { class: "derecha" },
            el("button", { type: "button", class: "boton boton-sutil", onclick: () => cerrar() }, "Cancelar"),
            botonGuardar),
        alEnviar: guardar,
    });
    dias[0].entrada.focus();

    async function guardar(evento) {
        evento.preventDefault();
        avisoForm.hidden = true;
        botonGuardar.disabled = true;
        try {
            await api(`/api/alumnos/${alumnoId}/horario`, {
                metodo: "PUT",
                cuerpo: { dias: dias.map((d) => ({ dia: d.dia, entrada: d.entrada.value || null, salida: d.salida.value || null })) },
            });
            avisoBreve("Horario guardado");
            cerrar();
            alGuardar?.();
        } catch (e) {
            avisoForm.textContent = e.message;
            avisoForm.hidden = false;
            botonGuardar.disabled = false;
        }
    }
}
