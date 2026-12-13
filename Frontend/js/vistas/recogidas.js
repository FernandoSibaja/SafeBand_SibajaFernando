// ============================================================
// Pantalla "Recogidas" (Administrador y Maestro) → GET /api/recogidas/hoy, cada 15 segundos
// A la salida: se busca al niño, se elige quién lo recoge (solo aparecen sus personas autorizadas),
// la persona dice su PIN y se toca "Entregar". La API valida todo y guarda cada intento.
// Abajo: los intentos rechazados de hoy (PIN incorrecto, persona no autorizada, PIN bloqueado).
// ============================================================

import { api } from "../api.js";
import { el, hora, avisoBreve, campo, crearCajon, normalizar } from "../ui.js";
import { cifra } from "../estado-alumnos.js";

const INTERVALO_MS = 15000;
const RECHAZOS = { PinIncorrecto: "PIN incorrecto", NoAutorizada: "No autorizada", Bloqueada: "PIN bloqueado" };

export function vistaRecogidas(contenedor) {
    let alumnos = [];
    let cerrarFormulario = null;

    const indicador = el("span", { class: "en-vivo" }, "Conectando…");
    const aviso = el("div", { class: "aviso aviso-error", role: "alert", hidden: true });
    const resumen = el("div", { class: "resumen-grupo", style: "margin-bottom:16px" });
    const buscador = el("input", { type: "search", class: "buscador", placeholder: "Buscar alumno o grupo", "aria-label": "Buscar alumno o grupo" });
    const casillaPendientes = el("input", { type: "checkbox", checked: true });
    const cuerpo = el("tbody", {}, filaMensaje("Cargando…", 4));
    const cuerpoRechazos = el("tbody", {});
    const seccionRechazos = el("section", { "aria-label": "Intentos rechazados de hoy", hidden: true },
        el("h2", { class: "subtitulo-seccion", style: "margin-top:24px" }, "Intentos rechazados hoy"),
        el("div", { class: "tabla-marco" },
            el("table", { class: "tabla-tarjetas" },
                el("thead", {}, el("tr", {},
                    el("th", { scope: "col" }, "Hora"),
                    el("th", { scope: "col" }, "Alumno"),
                    el("th", { scope: "col" }, "Quién intentó"),
                    el("th", { scope: "col" }, "Motivo"),
                    el("th", { scope: "col" }, "Lo registró"))),
                cuerpoRechazos)));

    contenedor.append(
        el("header", { class: "encabezado" },
            el("div", {},
                el("h1", {}, "Recogidas"),
                el("p", { class: "sub" }, "Entrega a cada niño solo a una persona autorizada, con su PIN.")),
            indicador),
        aviso,
        resumen,
        el("div", { class: "herramientas" },
            buscador,
            el("label", { class: "casilla" }, casillaPendientes, "Solo los que faltan por entregar")),
        el("div", { class: "tabla-marco" },
            el("table", { class: "tabla-tarjetas" },
                el("thead", {}, el("tr", {},
                    el("th", { scope: "col" }, "Alumno"),
                    el("th", { scope: "col" }, "Grupo"),
                    el("th", { scope: "col" }, "Estado"),
                    el("th", { scope: "col" }, el("span", { class: "oculto-visual" }, "Acciones")))),
                cuerpo)),
        seccionRechazos);

    buscador.addEventListener("input", dibujar);
    casillaPendientes.addEventListener("change", dibujar);
    let detenido = false;

    async function cargar() {
        try {
            const [lista, deHoy] = await Promise.all([api("/api/recogidas/hoy"), api("/api/recogidas")]);
            if (detenido) return;
            alumnos = lista;
            aviso.hidden = true;
            indicador.classList.remove("desconectado");
            indicador.textContent = `Actualizado ${new Date().toLocaleTimeString("es-MX", { hour: "2-digit", minute: "2-digit" })}`;
            dibujar();
            dibujarRechazos(deHoy.filter((r) => r.resultado !== "Entregado"));
        } catch (e) {
            if (detenido) return;
            aviso.textContent = `${e.message} Se reintentará en unos segundos.`;
            aviso.hidden = false;
            indicador.classList.add("desconectado");
            indicador.textContent = "Sin conexión";
        }
    }

    function dibujar() {
        const entregados = alumnos.filter((a) => a.recogida).length;
        resumen.replaceChildren(
            cifra(`${entregados} de ${alumnos.length}`, "entregados hoy", "ok"),
            cifra(alumnos.length - entregados, "faltan"),
            cifra(alumnos.filter((a) => !a.recogida && a.autorizados.length === 0).length, "faltan y no tienen a nadie autorizado",
                alumnos.some((a) => !a.recogida && a.autorizados.length === 0) ? "alerta" : null));

        const texto = normalizar(buscador.value);
        const visibles = alumnos.filter((a) => (!casillaPendientes.checked || !a.recogida)
            && (!texto || normalizar(`${a.nombre} ${a.grupo ?? ""}`).includes(texto)));
        cuerpo.replaceChildren(...(visibles.length === 0
            ? [filaMensaje(alumnos.length === 0 ? "No hay alumnos activos."
                : casillaPendientes.checked && !texto ? "Ya se entregaron todos. 🎉" : "Ningún alumno coincide.", 4)]
            : visibles.map(fila)));
    }

    function fila(a) {
        const r = a.recogida;
        return el("tr", { class: r ? "inactivo" : null },
            el("td", { class: "principal" }, a.nombre),
            el("td", { "data-etiqueta": "Grupo" }, a.grupo ?? el("span", { class: "secundario" }, "Sin grupo")),
            el("td", { "data-etiqueta": "Estado" },
                r ? el("span", { class: "etiqueta ok" }, `Entregado ${hora(r.hora)} a ${r.persona}${r.parentesco ? ` (${r.parentesco})` : ""}`)
                    : a.autorizados.length === 0 ? el("span", { class: "etiqueta alerta" }, "Nadie autorizado")
                    : el("span", { class: "etiqueta neutra" }, "Por entregar")),
            el("td", { class: "acciones" },
                !r && el("button", { type: "button", class: "boton boton-primario", onclick: () => abrirEntrega(a) }, "Entregar")));
    }

    function dibujarRechazos(rechazos) {
        seccionRechazos.hidden = rechazos.length === 0;
        cuerpoRechazos.replaceChildren(...rechazos.map((r) => el("tr", {},
            el("td", { class: "principal sin-corte" }, hora(r.hora)),
            el("td", { "data-etiqueta": "Alumno" }, r.alumno),
            el("td", { "data-etiqueta": "Quién intentó" }, r.persona ?? "—"),
            el("td", { "data-etiqueta": "Motivo" }, el("span", { class: "etiqueta alerta" }, RECHAZOS[r.resultado] ?? r.resultado)),
            el("td", { "data-etiqueta": "Lo registró" }, r.registradaPor))));
    }

    // ---------- Entregar ----------

    function abrirEntrega(a) {
        cerrarFormulario?.();
        const avisoForm = el("div", { class: "aviso aviso-error", role: "alert", hidden: true });
        const nombreGrupo = `entrega-${a.id}`;
        const opciones = a.autorizados.map((p, i) => el("label", { class: "casilla" },
            el("input", { type: "radio", name: nombreGrupo, value: p.id, checked: a.autorizados.length === 1 && i === 0, disabled: p.bloqueada }),
            el("span", {}, el("strong", {}, p.nombre), p.parentesco ? ` · ${p.parentesco}` : ""),
            p.bloqueada && el("span", { class: "etiqueta peligro" }, "PIN bloqueado")));
        const pin = campo("e-pin", "PIN de quien lo recoge",
            el("input", { id: "e-pin", type: "password", inputmode: "numeric", autocomplete: "off", maxlength: 4, pattern: "[0-9]{4}", class: "campo-pin" }),
            { ayuda: "Pídele a la persona que lo escriba o que te lo diga en voz baja." });
        const boton = el("button", { type: "submit", class: "boton boton-primario" }, "Entregar");

        const { cerrar } = crearCajon({
            titulo: `Entregar a ${a.nombre}`,
            subtitulo: a.grupo ? `Grupo ${a.grupo}` : null,
            contenido: a.autorizados.length === 0
                ? [el("div", { class: "aviso aviso-info" },
                    el("strong", {}, "Nadie está autorizado para recogerlo. "),
                    "No lo entregues: pide a la dirección que registre a la persona en «Autorizados para recoger».")]
                : [
                    avisoForm,
                    el("fieldset", { class: "lista-casillas", style: "max-height:none" },
                        el("legend", { class: "ayuda-campo" }, "¿Quién lo recoge?"), opciones),
                    pin.nodo,
                ],
            pie: [el("div", { class: "derecha" },
                el("button", { type: "button", class: "boton boton-sutil", onclick: () => cerrar() }, "Cancelar"),
                a.autorizados.length > 0 && boton)],
            alEnviar: entregar,
            alCerrar: () => { cerrarFormulario = null; },
        });
        cerrarFormulario = cerrar;
        (a.autorizados.length === 1 ? pin.input : document.querySelector(`input[name="${nombreGrupo}"]:not(:disabled)`))?.focus();

        async function entregar(evento) {
            evento.preventDefault();
            avisoForm.hidden = true;
            pin.limpiar();
            const elegida = document.querySelector(`input[name="${nombreGrupo}"]:checked`);
            if (!elegida) { mostrar("Elige quién lo recoge."); return; }
            if (!/^[0-9]{4}$/.test(pin.input.value)) { pin.ponerError("El PIN son 4 números."); pin.input.focus(); return; }
            boton.disabled = true;
            try {
                const r = await api("/api/recogidas", { metodo: "POST", cuerpo: { alumnoId: a.id, personaId: Number(elegida.value), pin: pin.input.value } });
                cerrar();
                avisoBreve(`${a.nombre} entregado a ${r.persona}`);
                window.dispatchEvent(new Event("alertas-cambiaron"));   // puede haber cerrado una alerta de salida
                cargar();
            } catch (e) {
                pin.input.value = "";
                if (/PIN incorrecto/i.test(e.message)) { pin.ponerError(e.message); pin.input.focus(); }
                else mostrar(e.message);
                cargar();   // los rechazos aparecen abajo
            } finally {
                boton.disabled = false;
            }
        }

        function mostrar(texto) {
            avisoForm.textContent = texto;
            avisoForm.hidden = false;
        }
    }

    cargar();
    const temporizador = setInterval(cargar, INTERVALO_MS);
    return () => { detenido = true; clearInterval(temporizador); cerrarFormulario?.(); };
}

function filaMensaje(texto, columnas) {
    return el("tr", {}, el("td", { class: "vacio", colspan: columnas }, texto));
}
