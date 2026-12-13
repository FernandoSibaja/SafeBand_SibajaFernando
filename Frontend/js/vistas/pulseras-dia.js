// ============================================================
// Pantalla "Pulseras del día" (Administrador y Maestro) → /api/pulseras-del-dia, cada 15 segundos
// En la mañana: se toma cualquier pulsera libre de la caja, se acerca a la terminal (o se elige de la lista),
// se elige al niño y se toca "Dar pulsera". Al entregarlo en la salida, la pulsera se libera sola.
// Abajo: las que ya trae cada niño, con "Quitar" por si hay que cambiarla.
// ============================================================

import { api } from "../api.js";
import { el, hora, avisoBreve, confirmar, normalizar, haceCuanto } from "../ui.js";
import { cifra } from "../estado-alumnos.js";

const INTERVALO_MS = 15000;
const ESPERA_TERMINAL_MS = 30000;

export function vistaPulserasDia(contenedor) {
    let datos = { pulseras: [], alumnosSinPulsera: [] };
    let pulseraElegida = null;     // Id
    let alumnoElegido = null;      // Id
    let esperando = null;          // temporizador de "Leer de la terminal"

    const indicador = el("span", { class: "en-vivo" }, "Conectando…");
    const aviso = el("div", { class: "aviso aviso-error", role: "alert", hidden: true });
    const resumen = el("div", { class: "resumen-grupo", style: "margin-bottom:16px" });

    // Paso 1: la pulsera
    const selectorPulsera = el("select", { id: "d-pulsera", "aria-label": "Pulsera libre" });
    const botonTerminal = el("button", { type: "button", class: "boton boton-sutil", onclick: leerTerminal }, "Leer de la terminal");
    const estadoTerminal = el("span", { class: "ayuda-campo", role: "status" });
    const ayudaPulsera = el("p", { class: "ayuda-campo", hidden: true });

    // Paso 2: el niño
    const buscador = el("input", { id: "d-buscar", type: "search", class: "buscador", placeholder: "Buscar por nombre, matrícula o grupo", "aria-label": "Buscar por nombre, matrícula o grupo" });
    const listaAlumnos = el("div", { class: "lista-casillas", role: "radiogroup", "aria-label": "Alumno", style: "max-height:320px" });

    // Confirmación
    const confirmacion = el("p", { class: "dia-confirmacion", "aria-live": "polite" });
    const botonDar = el("button", { type: "button", class: "boton boton-primario", onclick: dar, disabled: true }, "Dar pulsera");
    const avisoAsignar = el("div", { class: "aviso aviso-error", role: "alert", hidden: true });

    const cuerpo = el("tbody", {});

    contenedor.append(
        el("header", { class: "encabezado" },
            el("div", {},
                el("h1", {}, "Pulseras del día"),
                el("p", { class: "sub" }, "Dale a cada niño cualquier pulsera libre. Al entregarlo en la salida, regresa sola a la caja.")),
            indicador),
        aviso,
        resumen,
        el("section", { class: "dia-asignar", "aria-label": "Dar una pulsera" },
            avisoAsignar,
            el("div", { class: "dia-pasos" },
                el("div", { class: "campo" },
                    el("label", { for: "d-pulsera" }, "1. Pulsera"),
                    selectorPulsera,
                    ayudaPulsera,
                    el("div", { class: "busqueda-acciones", style: "margin:6px 0 0" }, botonTerminal, estadoTerminal)),
                el("div", { class: "campo" },
                    el("label", { for: "d-buscar" }, "2. Niño"),
                    buscador,
                    listaAlumnos)),
            el("div", { class: "dia-pie" }, confirmacion, botonDar)),
        el("h2", { class: "subtitulo-seccion", style: "margin-top:24px" }, "Ya traen pulsera"),
        el("div", { class: "tabla-marco" },
            el("table", { class: "tabla-tarjetas" },
                el("thead", {}, el("tr", {},
                    el("th", { scope: "col" }, "Alumno"),
                    el("th", { scope: "col" }, "Grupo"),
                    el("th", { scope: "col" }, "Pulsera"),
                    el("th", { scope: "col" }, "Desde"),
                    el("th", { scope: "col" }, "Última señal"),
                    el("th", { scope: "col" }, el("span", { class: "oculto-visual" }, "Acciones")))),
                cuerpo)));

    selectorPulsera.addEventListener("change", () => { pulseraElegida = Number(selectorPulsera.value) || null; actualizarConfirmacion(); });
    buscador.addEventListener("input", dibujarAlumnos);
    let detenido = false;

    async function cargar() {
        try {
            const d = await api("/api/pulseras-del-dia");
            if (detenido) return;
            datos = d;
            aviso.hidden = true;
            indicador.classList.remove("desconectado");
            indicador.textContent = `Actualizado ${new Date().toLocaleTimeString("es-MX", { hour: "2-digit", minute: "2-digit" })}`;
            dibujar();
        } catch (e) {
            if (detenido) return;
            aviso.textContent = `${e.message} Se reintentará en unos segundos.`;
            aviso.hidden = false;
            indicador.classList.add("desconectado");
            indicador.textContent = "Sin conexión";
        }
    }

    const libres = () => datos.pulseras.filter((p) => p.alumnoId == null);

    function dibujar() {
        const asignadas = datos.pulseras.filter((p) => p.alumnoId != null);
        resumen.replaceChildren(
            cifra(asignadas.length, asignadas.length === 1 ? "niño trae pulsera del día" : "niños traen pulsera del día", "ok"),
            cifra(libres().length, libres().length === 1 ? "pulsera libre en la caja" : "pulseras libres en la caja",
                libres().length < datos.alumnosSinPulsera.length ? "alerta" : null),
            cifra(datos.alumnosSinPulsera.length, "niños sin pulsera"));

        // Si la elegida ya no está libre (otra persona la dio), se quita
        if (pulseraElegida && !libres().some((p) => p.id === pulseraElegida)) pulseraElegida = null;
        if (alumnoElegido && !datos.alumnosSinPulsera.some((a) => a.id === alumnoElegido)) alumnoElegido = null;

        const sinRegistrar = datos.pulseras.length === 0;
        selectorPulsera.replaceChildren(
            el("option", { value: "" }, libres().length ? "Elige o acerca a la terminal…"
                : sinRegistrar ? "No hay pulseras del día" : "Todas las pulseras ya están dadas"),
            ...libres().map((p) => el("option", { value: p.id }, p.identificadorBle + (p.tieneSticker ? "" : " (sin sticker)"))));
        selectorPulsera.value = String(pulseraElegida ?? "");
        ayudaPulsera.hidden = libres().length > 0;
        ayudaPulsera.replaceChildren(...(sinRegistrar
            ? ["Ninguna pulsera está marcada como «Pulsera del día». Márcalas en ", el("a", { href: "#/pulseras" }, "Pulseras"),
               " (Editar → «Pulsera del día»). Solo el administrador puede hacerlo."]
            : ["Quítale la pulsera a alguien en «Ya traen pulsera» o marca más en «Pulseras»."]));

        dibujarAlumnos();
        cuerpo.replaceChildren(...(asignadas.length === 0
            ? [el("tr", {}, el("td", { class: "vacio", colspan: 6 }, "Todavía nadie trae pulsera del día."))]
            : asignadas.sort((a, b) => (a.alumno ?? "").localeCompare(b.alumno ?? "")).map(fila)));
    }

    function dibujarAlumnos() {
        const texto = normalizar(buscador.value);
        const visibles = datos.alumnosSinPulsera.filter((a) => !texto || normalizar(`${a.nombre} ${a.grupo ?? ""} ${a.matricula ?? ""}`).includes(texto));
        listaAlumnos.replaceChildren(...(visibles.length === 0
            ? [el("p", { class: "secundario" }, datos.alumnosSinPulsera.length === 0 ? "Todos traen pulsera. 🎉" : "Ningún alumno coincide.")]
            : visibles.map((a) => el("label", { class: "casilla" },
                el("input", {
                    type: "radio", name: "dia-alumno", value: a.id, checked: a.id === alumnoElegido,
                    onchange: () => { alumnoElegido = a.id; actualizarConfirmacion(); },
                }),
                el("span", {}, el("strong", {}, a.nombre), a.grupo ? ` · ${a.grupo}` : "", a.matricula ? ` · Mat. ${a.matricula}` : "")))));
        actualizarConfirmacion();
    }

    function actualizarConfirmacion() {
        const p = libres().find((x) => x.id === pulseraElegida);
        const a = datos.alumnosSinPulsera.find((x) => x.id === alumnoElegido);
        botonDar.disabled = !(p && a);
        confirmacion.replaceChildren(p && a
            ? el("span", {}, "La pulsera ", el("strong", {}, p.identificadorBle), " será de ", el("strong", { class: "dia-nombre" }, a.nombre))
            : el("span", { class: "secundario" }, !p ? "Elige la pulsera." : "Elige al niño."));
    }

    function fila(p) {
        return el("tr", {},
            el("td", { class: "principal" }, p.alumno),
            el("td", { "data-etiqueta": "Grupo" }, p.grupo ?? el("span", { class: "secundario" }, "Sin grupo")),
            el("td", { "data-etiqueta": "Pulsera", class: "sin-corte" }, p.identificadorBle),
            el("td", { "data-etiqueta": "Desde", class: "sin-corte" }, p.asignadaDesde ? hora(p.asignadaDesde) : "—"),
            el("td", { "data-etiqueta": "Última señal", class: "sin-corte" },
                p.ultimaLectura && p.asignadaDesde && p.ultimaLectura >= p.asignadaDesde
                    ? haceCuanto(p.ultimaLectura)
                    : el("span", { class: "etiqueta alerta" }, "Sin señal todavía")),
            el("td", { class: "acciones" },
                el("button", { type: "button", class: "boton boton-enlace", onclick: () => quitar(p) }, "Quitar")));
    }

    // ---------- Leer de la terminal: el sticker de la pulsera elige la pulsera ----------

    function leerTerminal() {
        clearInterval(esperando);
        const desde = Date.now();
        botonTerminal.disabled = true;
        estadoTerminal.textContent = "Acerca la pulsera a la terminal…";
        esperando = setInterval(async () => {
            if (detenido || Date.now() - desde > ESPERA_TERMINAL_MS) {
                terminarLectura("No se leyó nada. Revisa que la terminal esté encendida o elige la pulsera de la lista.");
                return;
            }
            try {
                const u = await api("/api/terminal/ultima");
                if (!u || new Date(u.hora).getTime() < desde - 2000) return;
                await cargar();   // por si la acaban de liberar
                const p = await buscarPorUid(u.uid);
                if (!p) terminarLectura("Esa etiqueta no es una pulsera del día. Regístrala en «Pulseras» o marca «Pulsera del día».");
                else if (p.alumnoId != null) terminarLectura(`La ${p.identificadorBle} ya la trae ${p.alumno}. Toma otra o quítasela primero.`);
                else {
                    pulseraElegida = p.id;
                    selectorPulsera.value = String(p.id);
                    actualizarConfirmacion();
                    terminarLectura(`Leída: ${p.identificadorBle}.`);
                    buscador.focus();
                }
            } catch { /* se reintenta en la siguiente vuelta */ }
        }, 1000);
    }

    // La lista no trae los UID; se pregunta a la API de qué pulsera es el sticker
    async function buscarPorUid(uid) {
        try {
            const r = await api(`/api/pulseras-del-dia/por-uid/${encodeURIComponent(uid)}`);
            return datos.pulseras.find((p) => p.id === r.id) ?? null;
        } catch {
            return null;
        }
    }

    function terminarLectura(texto) {
        clearInterval(esperando);
        esperando = null;
        botonTerminal.disabled = false;
        estadoTerminal.textContent = texto;
    }

    // ---------- Acciones ----------

    async function dar() {
        avisoAsignar.hidden = true;
        botonDar.disabled = true;
        try {
            const r = await api("/api/pulseras-del-dia/asignar", { metodo: "POST", cuerpo: { pulseraId: pulseraElegida, alumnoId: alumnoElegido } });
            avisoBreve(`${r.identificadorBle} → ${r.alumno}`);
            pulseraElegida = null;
            alumnoElegido = null;
            buscador.value = "";
            estadoTerminal.textContent = "";
            await cargar();
        } catch (e) {
            avisoAsignar.textContent = e.message;
            avisoAsignar.hidden = false;
            actualizarConfirmacion();
        }
    }

    async function quitar(p) {
        const ok = await confirmar({
            titulo: `¿Quitarle la pulsera a ${p.alumno}?`,
            mensaje: `La ${p.identificadorBle} regresa a la caja y ${p.alumno} se queda sin pulsera hasta que le des otra.`,
            aceptar: "Quitar",
            peligro: true,
        });
        if (!ok) return;
        try {
            await api(`/api/pulseras-del-dia/${p.id}/liberar`, { metodo: "POST" });
            avisoBreve(`${p.identificadorBle} regresó a la caja`);
            await cargar();
        } catch (e) {
            aviso.textContent = e.message;
            aviso.hidden = false;
        }
    }

    cargar();
    const temporizador = setInterval(cargar, INTERVALO_MS);
    return () => {
        detenido = true;
        clearInterval(temporizador);
        clearInterval(esperando);
    };
}
