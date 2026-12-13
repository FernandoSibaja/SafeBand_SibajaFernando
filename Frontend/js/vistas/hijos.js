// ============================================================
// Vista "Mis hijos" (rol Padre) → GET /api/mis-hijos, cada 10 segundos
// Una tarjeta por hijo: dónde está ahora (texto y plano), su estado y su recorrido de hoy.
// La API solo devuelve los hijos de este padre. El plano (GET /api/plano) se pide una vez.
// ============================================================

import { api } from "../api.js";
import { el, hora, haceCuanto, fechaHora, esReciente, avisoBreve, confirmar } from "../ui.js";
import { dibujarPlano } from "../plano.js";
import { abrirHorario, horaCorta } from "../horario.js";

const INTERVALO_MS = 10000;
const MINUTOS_RECIENTE = 30;   // si la última detección es más vieja, se dice "último lugar donde se detectó"

export function vistaHijos(contenedor) {
    const indicador = el("span", { class: "en-vivo" }, "Conectando…");
    const aviso = el("div", { class: "aviso aviso-error", role: "alert", hidden: true });
    const lista = el("div", { class: "hijos-padre" }, el("p", { class: "estado" }, "Cargando…"));

    contenedor.append(
        el("header", { class: "encabezado" },
            el("div", {},
                el("h1", {}, "Mis hijos"),
                el("p", { class: "sub" }, "Dónde se detectó su pulsera dentro de la escuela. Se actualiza solo.")),
            indicador),
        aviso,
        tarjetaTelegram(),
        lista);

    let detenido = false;
    let plano = null;   // { ancho, alto, zonas }; null mientras no se haya podido cargar
    let escuela = null; // { nombre, telefono } para "Llamar a la escuela"
    let alertas = [];   // alertas activas de sus hijos: SOS, pulsera quitada y sin señal
    let busquedas = []; // búsquedas en vivo activas de sus hijos
    let recogidas = []; // con quién salieron hoy

    async function cargar() {
        // "Hoy" según la hora del celular del padre: desde la medianoche local
        const medianoche = new Date();
        medianoche.setHours(0, 0, 0, 0);
        try {
            // El plano casi nunca cambia: se pide hasta conseguirlo y luego se reutiliza.
            // Si falla, las tarjetas se muestran solo con texto.
            const [hijos, planoNuevo, escuelaNueva, alertasNuevas, busquedasNuevas, recogidasNuevas] = await Promise.all([
                api(`/api/mis-hijos?desde=${encodeURIComponent(medianoche.toISOString())}`),
                plano ? plano : api("/api/plano").catch(() => null),
                escuela ? escuela : api("/api/datos-escuela").catch(() => null),
                api("/api/alertas?activas=true").catch(() => alertas),
                api("/api/busquedas").catch(() => busquedas),
                api(`/api/recogidas?desde=${encodeURIComponent(medianoche.toISOString())}`).catch(() => recogidas),
            ]);
            plano = planoNuevo;
            escuela = escuelaNueva;
            alertas = alertasNuevas;
            busquedas = busquedasNuevas;
            recogidas = recogidasNuevas;
            if (detenido) return;
            aviso.hidden = true;
            indicador.classList.remove("desconectado");
            indicador.textContent = `Actualizado ${new Date().toLocaleTimeString("es-MX", { hour: "2-digit", minute: "2-digit" })}`;
            dibujar(hijos);
        } catch (e) {
            if (detenido) return;
            aviso.textContent = `${e.message} Se reintentará en unos segundos.`;
            aviso.hidden = false;
            indicador.classList.add("desconectado");
            indicador.textContent = "Sin conexión";
        }
    }

    function dibujar(hijos) {
        if (hijos.length === 0) {
            lista.replaceChildren(el("div", { class: "pendiente" },
                el("strong", {}, "Todavía no tienes alumnos vinculados. "),
                "La escuela debe agregarte como tutor de tus hijos. Si crees que es un error, comunícate con la escuela."));
            return;
        }
        lista.replaceChildren(...hijos.map((h) => tarjeta(h, plano, alertas.filter((a) => a.alumnoId === h.alumnoId), escuela,
            busquedas.find((b) => b.alumnoId === h.alumnoId), recogidas.find((r) => r.alumnoId === h.alumnoId), cargar)));
    }

    cargar();
    const temporizador = setInterval(cargar, INTERVALO_MS);
    return () => { detenido = true; clearInterval(temporizador); };
}

function tarjeta(h, plano, alertasHijo, escuela, busqueda, recogida, recargar) {
    const u = h.ultima;
    const alertaSos = alertasHijo.find((a) => a.tipo === "Sos");
    const sinSenal = alertasHijo.find((a) => a.tipo === "SinSenal");
    const quitada = alertasHijo.find((a) => a.tipo === "PulseraQuitada");
    const salida = alertasHijo.find((a) => a.tipo === "SalidaSinRecogida");
    const reciente = u && (Date.now() - new Date(u.timestamp).getTime()) / 60000 < MINUTOS_RECIENTE;

    return el("article", { class: u?.sos ? "hijo-tarjeta sos" : "hijo-tarjeta", "aria-label": h.nombre },
        el("header", { class: "hijo-tarjeta-encabezado" },
            el("h2", {}, h.nombre),
            h.pulsera
                ? el("span", { class: "etiqueta azul" }, h.pulsera)
                : el("span", { class: "etiqueta neutra" }, "Sin pulsera")),

        // Lo más importante primero: ¿pidió ayuda?
        u?.sos && el("div", { class: "alerta-sos", role: "alert" },
            el("p", {},
                el("strong", {}, "Pidió ayuda (SOS). "),
                alertaSos
                    ? `Presionó el botón a las ${hora(alertaSos.inicio)} (${haceCuanto(alertaSos.inicio)})${alertaSos.zona ? ` en ${alertaSos.zona}` : ""}. `
                    : `Presionó el botón ${haceCuanto(u.timestamp)}. `,
                "La escuela ya recibió el aviso y lo está verificando."),
            escuela?.telefono && el("a", { class: "boton boton-blanco", href: `tel:${escuela.telefono.replace(/[^0-9+]/g, "")}` },
                `Llamar a la escuela · ${escuela.telefono}`)),

        // Ya salió de la escuela con alguien autorizado
        recogida && el("p", { class: "aviso aviso-info" },
            el("strong", {}, `Salió de la escuela a las ${hora(recogida.hora)} `),
            `con ${recogida.persona}${recogida.parentesco ? ` (${recogida.parentesco})` : ""}.`),

        // Avisos que la escuela está atendiendo (no son urgentes como el SOS)
        salida && el("p", { class: "alerta-hijo", role: "status" },
            el("strong", {}, "Dejó de detectarse en la salida "),
            `a las ${hora(salida.inicio)} y no hay una recogida registrada. La escuela ya recibió el aviso.`),
        sinSenal && el("p", { class: "alerta-hijo", role: "status" },
            el("strong", {}, "Su pulsera dejó de detectarse "),
            `a las ${hora(sinSenal.inicio)}${sinSenal.zona ? `, en ${sinSenal.zona}` : ""}. La escuela ya recibió el aviso.`),
        quitada && el("p", { class: "alerta-hijo", role: "status" },
            el("strong", {}, "Se quitó la pulsera "),
            `a las ${hora(quitada.inicio)}${quitada.zona ? ` en ${quitada.zona}` : ""}. La escuela ya recibió el aviso.`),

        el("div", { class: "hijo-ahora" },
            !u
                ? el("p", { class: "secundario" }, h.pulsera
                    ? "Su pulsera todavía no ha sido detectada por ningún nodo."
                    : "Todavía no tiene pulsera asignada. La escuela se la dará.")
                : [
                    el("p", { class: "hijo-ahora-etiqueta" }, !reciente ? "Último lugar donde se detectó" : u.senalDebil ? "Cerca de" : "Está en"),
                    el("p", { class: "hijo-ahora-zona" }, u.zona),
                    el("p", { class: "secundario" },
                        esReciente(u.timestamp) ? `${haceCuanto(u.timestamp)} (${hora(u.timestamp)})` : `el ${fechaHora(u.timestamp)}`),
                    el("div", { class: "etiquetas", style: "margin-top:10px" },
                        // Con la correa normal (sin reed) la pulsera siempre dice "puesta": solo se avisa lo contrario
                        !u.puesta && el("span", { class: "etiqueta alerta" }, "Pulsera quitada"),
                        u.bateriaBaja && el("span", { class: "etiqueta alerta" }, "Batería baja")),
                ]),

        u && planoDelHijo(h, u, reciente, plano),

        // Búsqueda en vivo: si ya hay una (p. ej. la inició un SOS) se entra a verla; si no, se puede iniciar
        busqueda
            ? el("div", { class: "aviso aviso-info busqueda-acciones" },
                el("span", {}, el("strong", {}, "Búsqueda en vivo activa. "), "Se ve su ubicación cada segundo."),
                el("a", { class: "boton boton-primario", href: `#/busqueda?id=${busqueda.id}` }, "Ver en vivo"))
            : h.pulsera && el("div", { class: "busqueda-acciones" },
                el("a", { class: "boton boton-sutil", href: `#/busqueda?alumno=${h.alumnoId}` }, "Buscar en vivo")),

        // Su horario: el padre captura los días que entra antes o sale más tarde
        el("div", { class: "hijo-horario" },
            el("p", {},
                el("strong", {}, "Horario de hoy: "),
                h.horario ? `${horaCorta(h.horario.entrada)} a ${horaCorta(h.horario.salida)}` : "no hay clases",
                h.horario?.especial && el("span", { class: "etiqueta azul", style: "margin-left:8px" }, "Distinto al normal")),
            el("button", { type: "button", class: "boton boton-sutil", onclick: () => abrirHorario(h.alumnoId, { alGuardar: recargar }) },
                "Cambiar horario")),

        el("section", { class: "recorrido", "aria-label": `Recorrido de hoy de ${h.nombre}` },
            el("h3", {}, "Hoy"),
            h.recorrido.length === 0
                ? el("p", { class: "secundario" }, "Sin movimientos registrados hoy.")
                : el("ol", {}, h.recorrido.map((t) => el("li", {},
                    el("span", { class: "recorrido-hora" }, rango(t)),
                    el("span", {}, t.zona))))));
}

// ---------- Avisos por Telegram ----------
// El padre vincula su cuenta una vez: la API da un enlace t.me/<bot>?start=<código>; al tocar «Iniciar»
// en Telegram, la página pregunta cada 3 s hasta que la API confirma. Después le llega un mensaje con cada SOS.
function tarjetaTelegram() {
    const caja = el("section", { class: "telegram-tarjeta", "aria-label": "Avisos por Telegram", hidden: true });
    let esperando = null;

    async function mostrar() {
        let estado;
        try { estado = await api("/api/telegram"); } catch { return; }
        if (!estado.disponible) { caja.hidden = true; return; }
        caja.hidden = false;
        if (estado.vinculado) {
            caja.replaceChildren(
                el("p", {}, el("strong", {}, "Recibes avisos por Telegram. "), "Te llegará un mensaje si alguno de tus hijos pide ayuda, se quita la pulsera o deja de detectarse."),
                el("button", { type: "button", class: "boton boton-sutil", onclick: desvincular }, "Dejar de recibirlos"));
        } else {
            caja.replaceChildren(
                el("p", {}, el("strong", {}, "¿Quieres enterarte al momento? "), "Recibe un mensaje en Telegram si alguno de tus hijos pide ayuda (SOS), se quita la pulsera o deja de detectarse."),
                el("button", { type: "button", class: "boton boton-primario", onclick: vincular }, "Recibir avisos por Telegram"));
        }
    }

    async function vincular() {
        let enlace;
        try { enlace = await api("/api/telegram/vincular", { metodo: "POST" }); }
        catch (e) { caja.replaceChildren(el("p", { class: "aviso aviso-error" }, e.message)); return; }
        caja.replaceChildren(
            el("p", {}, el("strong", {}, "1. "), "Abre Telegram con este botón y toca ", el("strong", {}, "«Iniciar»"), "."),
            el("a", { class: "boton boton-primario", href: enlace.enlace, target: "_blank", rel: "noopener" }, "Abrir Telegram"),
            el("p", { class: "secundario", role: "status" }, "2. Esperando a que toques «Iniciar»… (el enlace vence en 15 minutos)"),
            el("button", { type: "button", class: "boton boton-enlace", onclick: cancelar }, "Cancelar"));
        const hasta = new Date(enlace.expira).getTime();
        esperando = setInterval(async () => {
            if (Date.now() > hasta) { cancelar(); return; }
            try {
                const estado = await api("/api/telegram/revisar", { metodo: "POST" });
                if (estado.vinculado) { cancelar(); avisoBreve("¡Listo! Ya recibes avisos por Telegram"); }
            } catch { /* se reintenta en la siguiente vuelta */ }
        }, 3000);
    }

    function cancelar() {
        clearInterval(esperando);
        esperando = null;
        mostrar();
    }

    async function desvincular() {
        const ok = await confirmar({
            titulo: "¿Dejar de recibir avisos por Telegram?",
            mensaje: "Si tu hijo pide ayuda, solo lo verás aquí en la página.",
            aceptar: "Dejar de recibirlos",
        });
        if (!ok) return;
        try { await api("/api/telegram", { metodo: "DELETE" }); } catch { /* igual se vuelve a pintar */ }
        mostrar();
    }

    mostrar();
    return caja;
}

// Plano de la última detección (null si la escuela no ha dibujado zonas). Según cómo la ubicó la API:
// - "Nodo": se resalta la zona (el nodo de su salón es el que mejor lo oye).
// - "Triangulacion": se resalta la zona donde cae el punto y se dibuja el punto con su círculo de incertidumbre.
// - "Cercania": señal débil; se resalta tenue la zona del nodo más cercano, sin punto.
function planoDelHijo(h, u, reciente, plano) {
    if (!plano || plano.zonas.length === 0) return null;
    const enPlano = plano.zonas.some((z) => z.id === u.zonaId);
    const conPunto = u.metodo === "Triangulacion" && u.posicion != null;
    const estilo = u.sos ? "sos" : !reciente ? "antigua" : u.senalDebil ? "cerca" : "actual";
    const descripcion = enPlano
        ? `Plano de la escuela: ${h.nombre} ${!reciente ? "se detectó por última vez en" : u.senalDebil ? "está cerca de" : "está en"} ${u.zona}`
            + (conPunto ? `, a unos ${Math.round(u.posicion.radio)} metros del punto marcado` : "")
        : "Plano de la escuela";
    const nota = !enPlano ? `La zona «${u.zona}» todavía no está dibujada en el plano.`
        : conPunto ? `El círculo marca la ubicación aproximada (±${Math.round(u.posicion.radio)} m).`
        : u.senalDebil ? "Señal débil: está en los alrededores de esta zona."
        : null;
    return el("div", { class: "hijo-plano" },
        el("div", { class: "plano-marco" },
            dibujarPlano(plano.zonas, {
                resaltada: enPlano ? u.zonaId : null,
                estilo,
                marcador: h.nombre.trim().charAt(0).toUpperCase(),
                punto: conPunto ? u.posicion : null,
                etiqueta: descripcion,
            })),
        nota && el("p", { class: "secundario nota" }, nota));
}

// "8:02 – 8:40", o solo "8:02" si fue una sola detección
function rango(t) {
    const corta = (iso) => new Date(iso).toLocaleTimeString("es-MX", { hour: "numeric", minute: "2-digit" });
    const a = corta(t.desde), b = corta(t.hasta);
    return a === b ? a : `${a} – ${b}`;
}
