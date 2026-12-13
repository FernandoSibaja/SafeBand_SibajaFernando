// ============================================================
// Pantalla "Alertas" (Administrador y Maestro) → GET /api/alertas, cada 10 segundos
// - Arriba, las ACTIVAS (SOS en rojo; pulsera quitada y sin señal en naranja) con su botón "Desactivar" (solo si a esta cuenta le toca:
//   el director siempre; el maestro, si es titular del grupo del niño).
// - Abajo, el historial de los últimos 7 días: cuándo se activó, cuándo se desactivó y desde dónde.
// La API solo devuelve las alertas que le tocan a cada quien.
// ============================================================

import { api } from "../api.js";
import { el, hora, haceCuanto, fechaHora, avisoBreve, confirmar } from "../ui.js";

const INTERVALO_MS = 10000;
// Texto, qué se le pide a quien la desactiva y cómo se cerró sola ("desde la pulsera")
const TIPOS = {
    Sos: { texto: "SOS", desactivar: "Hazlo cuando alguien de la escuela ya haya visto al niño y esté bien.", sola: "desde la pulsera" },
    PulseraQuitada: { texto: "Pulsera quitada", desactivar: "Hazlo si ya sabes por qué se la quitó (por ejemplo, en educación física). No se volverá a avisar hasta que se la ponga de nuevo.", sola: "se la volvió a poner" },
    SalidaSinRecogida: { texto: "Salida sin recogida", desactivar: "Hazlo cuando ya sepas con quién salió o lo hayan encontrado. Si salió con alguien autorizado, mejor registra su recogida: la alerta se cierra sola.", sola: "se volvió a detectar o se registró su recogida" },
    SinSenal: { texto: "Sin señal", desactivar: "Hazlo si ya sabes dónde está el niño. No se volverá a avisar hasta que un nodo lo detecte de nuevo.", sola: "se volvió a detectar" },
};
const tipo = (a) => TIPOS[a.tipo] ?? { texto: a.tipo, desactivar: "", sola: "sola" };

export function vistaAlertas(contenedor) {
    const indicador = el("span", { class: "en-vivo" }, "Conectando…");
    const aviso = el("div", { class: "aviso aviso-error", role: "alert", hidden: true });
    const activas = el("div", { class: "alertas-activas" });
    const busquedas = el("div", { class: "alertas-activas", style: "margin-top:12px" });
    const cuerpo = el("tbody", {}, filaMensaje("Cargando…"));

    contenedor.append(
        el("header", { class: "encabezado" },
            el("div", {},
                el("h1", {}, "Alertas"),
                el("p", { class: "sub" }, "SOS, pulsera quitada y sin señal. Se quedan activas hasta que la pulsera vuelve a la normalidad o alguien las desactiva aquí.")),
            indicador),
        aviso,
        activas,
        busquedas,
        el("section", { "aria-label": "Historial de alertas" },
            el("h2", { class: "subtitulo-seccion" }, "Últimos 7 días"),
            el("div", { class: "tabla-marco" },
                el("table", { class: "tabla-tarjetas" },
                    el("thead", {}, el("tr", {},
                        el("th", { scope: "col" }, "Alerta"),
                        el("th", { scope: "col" }, "Alumno"),
                        el("th", { scope: "col" }, "Grupo"),
                        el("th", { scope: "col" }, "Dónde"),
                        el("th", { scope: "col" }, "Se activó"),
                        el("th", { scope: "col" }, "Se desactivó"))),
                    cuerpo))));

    let detenido = false;

    async function cargar() {
        try {
            const [lista, enBusqueda] = await Promise.all([api("/api/alertas"), api("/api/busquedas").catch(() => [])]);
            if (detenido) return;
            aviso.hidden = true;
            indicador.classList.remove("desconectado");
            indicador.textContent = `Actualizado ${new Date().toLocaleTimeString("es-MX", { hour: "2-digit", minute: "2-digit" })}`;
            dibujar(lista);
            // Búsquedas en vivo activas (las de un SOS se inician solas)
            busquedas.replaceChildren(...enBusqueda.map((b) => el("div", { class: "aviso aviso-info busqueda-acciones", style: "margin:0" },
                el("span", {}, el("strong", {}, `Búsqueda en vivo · ${b.alumno}. `),
                    `${b.origen === "Sos" ? "La inició un SOS" : `La inició ${b.iniciadaPor ?? "alguien"}`} a las ${hora(b.inicio)}.`),
                el("a", { class: "boton boton-primario", href: `#/busqueda?id=${b.id}` }, "Ver en vivo"))));
        } catch (e) {
            if (detenido) return;
            aviso.textContent = `${e.message} Se reintentará en unos segundos.`;
            aviso.hidden = false;
            indicador.classList.add("desconectado");
            indicador.textContent = "Sin conexión";
        }
    }

    function dibujar(lista) {
        const abiertas = lista.filter((a) => !a.fin);
        activas.replaceChildren(...(abiertas.length === 0
            ? [el("div", { class: "aviso aviso-info" }, "No hay alertas activas.")]
            : abiertas.map(tarjetaActiva)));
        const cerradas = lista.filter((a) => a.fin);
        cuerpo.replaceChildren(...(cerradas.length === 0
            ? [filaMensaje("Sin alertas en los últimos 7 días.")]
            : cerradas.map(filaHistorial)));
    }

    function tarjetaActiva(a) {
        const t = tipo(a);
        return el("article", { class: a.tipo === "Sos" ? "alerta-activa" : "alerta-activa aviso-alerta", role: "alert", "aria-label": `${t.texto} de ${a.alumno}` },
            el("div", {},
                el("p", { class: "alerta-activa-titulo" }, `${t.texto} · ${a.alumno}`),
                el("p", {},
                    [a.grupo && `Grupo ${a.grupo}`, a.zona && (a.tipo === "SinSenal" ? `visto por última vez en ${a.zona}` : `en ${a.zona}`),
                        `desde las ${hora(a.inicio)} (${haceCuanto(a.inicio)})`]
                        .filter(Boolean).join(" · ")),
                !a.puedoDesactivar && el("p", { class: "alerta-activa-nota" }, "Solo el director o el maestro de su grupo pueden desactivarla.")),
            el("div", { class: "busqueda-acciones", style: "margin:0" },
                el("a", { class: "boton boton-blanco", href: `#/busqueda?alumno=${a.alumnoId}` }, "Buscar en vivo"),
                a.puedoDesactivar && el("button", { type: "button", class: "boton boton-blanco", onclick: () => desactivar(a) }, "Desactivar")));
    }

    async function desactivar(a) {
        const t = tipo(a);
        const ok = await confirmar({
            titulo: `¿Desactivar «${t.texto}» de ${a.alumno}?`,
            mensaje: `${t.desactivar} Quedará registrado que la desactivaste tú.`,
            aceptar: "Desactivar",
        });
        if (!ok) return;
        try {
            await api(`/api/alertas/${a.id}/desactivar`, { metodo: "POST" });
            avisoBreve("Alerta desactivada");
            window.dispatchEvent(new Event("alertas-cambiaron"));   // el contador del menú se actualiza ya
            cargar();
        } catch (e) {
            aviso.textContent = e.message;
            aviso.hidden = false;
        }
    }

    cargar();
    const temporizador = setInterval(cargar, INTERVALO_MS);
    return () => { detenido = true; clearInterval(temporizador); };
}

function filaHistorial(a) {
    const desde = a.desactivadaDesde === "Pulsera" ? tipo(a).sola
        : a.desactivadaPor ? `por ${a.desactivadaPor}` : "desde la página";
    return el("tr", {},
        el("td", { class: "principal" }, tipo(a).texto),
        el("td", { "data-etiqueta": "Alumno" }, a.alumno),
        el("td", { "data-etiqueta": "Grupo" }, a.grupo ?? el("span", { class: "secundario" }, "—")),
        el("td", { "data-etiqueta": "Dónde" }, a.zona ?? "—"),
        el("td", { "data-etiqueta": "Se activó", class: "sin-corte" }, fechaHora(a.inicio)),
        el("td", { "data-etiqueta": "Se desactivó" }, `${hora(a.fin)} ${desde} (${duracion(a.inicio, a.fin)})`));
}

// "a los 3 min", "a los 45 s"
function duracion(inicio, fin) {
    const s = Math.max(0, Math.round((new Date(fin) - new Date(inicio)) / 1000));
    if (s < 60) return `a los ${s} s`;
    const m = Math.round(s / 60);
    return m < 60 ? `a los ${m} min` : `a las ${Math.floor(m / 60)} h ${m % 60} min`;
}

function filaMensaje(texto) {
    return el("tr", {}, el("td", { class: "vacio", colspan: 6 }, texto));
}
