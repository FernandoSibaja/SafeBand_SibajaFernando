// ============================================================
// Pantalla "Búsqueda en vivo" (Administrador, Maestro y Padre) → GET /api/busquedas/{id}/en-vivo, cada segundo
// Se llega desde "Buscar en vivo":
//   #/busqueda?alumno=5  → inicia la búsqueda (o toma la que ya estaba activa) y pasa a ?id=
//   #/busqueda?id=3      → solo la muestra
// Mientras dura, los nodos mandan la pulsera cada segundo y aquí se ve el punto triangulado con
// las lecturas de los últimos 8 s
// (promedio por nodo; solo cambia de cuarto si el nuevo gana con claridad). Dura hasta que alguien toca "Terminar búsqueda".
// ============================================================

import { api } from "../api.js";
import { el, hora, haceCuanto, avisoBreve, confirmar } from "../ui.js";
import { dibujarPlano } from "../plano.js";

const INTERVALO_MS = 1000;
const SEGUNDOS_SIN_LECTURAS = 15;   // más que esto sin lecturas nuevas = ningún nodo la está oyendo

export function vistaBusqueda(contenedor, { parametros }) {
    const titulo = el("h1", {}, "Búsqueda en vivo");
    const sub = el("p", { class: "sub" }, "Preparando…");
    const indicador = el("span", { class: "en-vivo" }, "Conectando…");
    const aviso = el("div", { class: "aviso aviso-error", role: "alert", hidden: true });
    const estado = el("section", { class: "busqueda-estado", "aria-live": "polite" }, el("p", { class: "secundario" }, "Cargando…"));
    const marco = el("div", { class: "plano-marco" });
    const nodos = el("section", { "aria-label": "Nodos que oyen la pulsera" });
    const acciones = el("div", { class: "busqueda-acciones" });

    contenedor.append(
        el("header", { class: "encabezado" }, el("div", {}, titulo, sub), indicador),
        aviso, estado, marco, nodos, acciones,
        el("p", { class: "secundario nota" },
            "Mientras dure la búsqueda, los nodos mandan esta pulsera cada segundo (gasta más datos). ",
            "Al iniciarla, puede tardar hasta 10 s en empezar a moverse."));

    let detenido = false;
    let id = parametros.get("id");
    let plano = null;
    let enCurso = false;
    let temporizador = null;

    function error(texto) {
        aviso.textContent = texto;
        aviso.hidden = false;
    }

    async function arrancar() {
        try {
            const alumno = Number(parametros.get("alumno"));
            if (!id && alumno) {
                const b = await api("/api/busquedas", { metodo: "POST", cuerpo: { alumnoId: alumno } });
                id = String(b.id);
                history.replaceState(null, "", `#/busqueda?id=${id}`);   // recargar no inicia otra
            }
            if (!id) { error("No se indicó a quién buscar."); sub.textContent = ""; return; }
            plano = await api("/api/plano").catch(() => null);
            if (detenido) return;
            await cargar();
            temporizador = setInterval(cargar, INTERVALO_MS);
        } catch (e) {
            error(e.message);
            sub.textContent = "";
        }
    }

    async function cargar() {
        if (enCurso || detenido) return;   // si la red va lenta, no se enciman las peticiones
        enCurso = true;
        try {
            const d = await api(`/api/busquedas/${id}/en-vivo`);
            if (detenido) return;
            aviso.hidden = true;
            indicador.classList.remove("desconectado");
            indicador.textContent = `Actualizado ${new Date().toLocaleTimeString("es-MX")}`;
            dibujar(d);
        } catch (e) {
            if (detenido) return;
            error(`${e.message} Se reintenta cada segundo.`);
            indicador.classList.add("desconectado");
            indicador.textContent = "Sin conexión";
        } finally {
            enCurso = false;
        }
    }

    function dibujar({ busqueda: b, ultima: u, nodos: oyentes }) {
        titulo.textContent = `Búsqueda en vivo · ${b.alumno}`;
        sub.textContent = `${b.origen === "Sos" ? "La inició un SOS" : `La inició ${b.iniciadaPor ?? "alguien"}`} a las ${hora(b.inicio)}`
            + (b.pulsera ? ` · pulsera ${b.pulsera}` : "");

        if (b.fin) {
            clearInterval(temporizador);
            estado.replaceChildren(el("div", { class: "aviso aviso-info" }, `La búsqueda terminó a las ${hora(b.fin)}.`));
            acciones.replaceChildren(el("a", { class: "boton boton-primario", href: "#/" }, "Volver"));
            return;
        }

        const segundos = u ? (Date.now() - new Date(u.timestamp).getTime()) / 1000 : Infinity;
        const sinLecturas = segundos > SEGUNDOS_SIN_LECTURAS;
        const p = u?.posicion;

        estado.className = u?.sos ? "busqueda-estado sos" : sinLecturas ? "busqueda-estado perdido" : "busqueda-estado";
        estado.replaceChildren(...(
            !u
                ? [el("p", {}, "Esperando la primera lectura de algún nodo…")]
                : [
                    el("p", { class: "hijo-ahora-etiqueta" },
                        sinLecturas ? "Último lugar donde se detectó" : u.senalDebil ? "Cerca de" : "Está en"),
                    el("p", { class: "busqueda-zona" }, u.zona),
                    el("p", {}, [
                        p && `±${Math.round(p.radio)} m`,
                        `${oyentes.length} ${oyentes.length === 1 ? "nodo lo oye" : "nodos lo oyen"}`,
                        `última lectura ${haceCuanto(u.timestamp)}`,
                        u.sos && "SOS activo",
                        !u.puesta && "pulsera quitada",
                    ].filter(Boolean).join(" · ")),
                    sinLecturas && el("p", { class: "busqueda-perdido" },
                        "Ningún nodo la oye ahora: puede estar fuera del alcance (otro piso, afuera del edificio) o sin batería."),
                ].filter(Boolean)));

        if (plano && plano.zonas.length > 0 && u) {
            const conPunto = u.metodo === "Triangulacion" && p != null;
            marco.hidden = false;
            marco.replaceChildren(dibujarPlano(plano.zonas, {
                resaltada: plano.zonas.some((z) => z.id === u.zonaId) ? u.zonaId : null,
                estilo: u.sos ? "sos" : sinLecturas ? "antigua" : u.senalDebil ? "cerca" : "actual",
                marcador: b.alumno.trim().charAt(0).toUpperCase(),
                punto: conPunto ? p : null,
                nodos: oyentes.filter((n) => n.x != null && n.y != null)
                    .map((n) => ({ x: n.x, y: n.y, etiqueta: n.codigo, actual: true })),
                etiqueta: `Plano: ${b.alumno} ${sinLecturas ? "se detectó por última vez en" : "está en"} ${u.zona}`,
            }));
        } else {
            marco.hidden = true;
        }

        nodos.replaceChildren(oyentes.length === 0 ? "" : el("div", { class: "tabla-marco" },
            el("table", { class: "tabla-tarjetas" },
                el("thead", {}, el("tr", {},
                    el("th", { scope: "col" }, "Nodo"),
                    el("th", { scope: "col" }, "Zona"),
                    el("th", { scope: "col" }, "Señal"),
                    el("th", { scope: "col" }, "Distancia aprox."))),
                el("tbody", {}, oyentes.map((n) => el("tr", {},
                    el("td", { class: "principal" }, n.codigo),
                    el("td", { "data-etiqueta": "Zona" }, n.zona),
                    el("td", { "data-etiqueta": "Señal", class: "num" }, `${n.rssi} dBm`),
                    el("td", { "data-etiqueta": "Distancia aprox.", class: "num" }, `${n.distancia} m`)))))));

        acciones.replaceChildren(
            b.puedoTerminar
                ? el("button", { type: "button", class: "boton boton-peligro", onclick: () => terminar(b) }, "Terminar búsqueda")
                : el("p", { class: "secundario" }, "Solo la escuela o quien la inició puede terminar esta búsqueda."));
    }

    async function terminar(b) {
        const ok = await confirmar({
            titulo: `¿Terminar la búsqueda de ${b.alumno}?`,
            mensaje: "Los nodos volverán a mandar su pulsera cada 10 s. Hazlo cuando ya lo hayan encontrado.",
            aceptar: "Terminar búsqueda",
            peligro: true,
        });
        if (!ok) return;
        try {
            await api(`/api/busquedas/${id}/terminar`, { metodo: "POST" });
            avisoBreve("Búsqueda terminada");
            cargar();
        } catch (e) {
            error(e.message);
        }
    }

    arrancar();
    return () => { detenido = true; clearInterval(temporizador); };
}
