// ============================================================
// Pantalla "Autorizados para recoger" (solo Administrador)
// - Lista de personas que pueden recoger alumnos (tutores, abuelos, choferes…), a quién y hasta cuándo.
// - Formulario en un panel lateral: nombre, parentesco, teléfono, vigencia y casillas de alumnos.
//   "Es tutor" llena los datos y marca a sus hijos.
// - Cada persona tiene un PIN de 4 dígitos. Solo se ve al darla de alta o al generar uno nuevo
//   (la API guarda solo su hash): se imprime y se le entrega.
// API: /api/autorizados, /api/alumnos, /api/tutores
// ============================================================

import { api } from "../api.js";
import { el, icono, logo, avisoBreve, confirmar, campo, crearCajon, normalizar } from "../ui.js";
import { botonLeerTerminal } from "../nfc.js";

export function vistaAutorizados(contenedor) {
    let personas = [];
    let incluirInactivos = false;
    let cerrarFormulario = null;

    const conteo = el("p", { class: "sub" }, "Cargando…");
    const aviso = el("div", { class: "aviso aviso-error", role: "alert", hidden: true });
    const cuerpo = el("tbody", {}, filaMensaje("Cargando…"));

    contenedor.append(
        el("header", { class: "encabezado" },
            el("div", {}, el("h1", {}, "Autorizados para recoger"), conteo),
            el("button", { type: "button", class: "boton boton-primario", onclick: () => abrirFormulario(null) },
                icono("mas", 18), "Agregar persona")),
        aviso,
        el("div", { class: "herramientas" },
            el("label", { class: "casilla" },
                el("input", { type: "checkbox", onchange: (e) => { incluirInactivos = e.target.checked; cargar(); } }),
                "Mostrar dados de baja")),
        el("div", { class: "tabla-marco" },
            el("table", { class: "tabla-tarjetas" },
                el("thead", {}, el("tr", {},
                    el("th", { scope: "col" }, "Persona"),
                    el("th", { scope: "col" }, "Puede recoger a"),
                    el("th", { scope: "col" }, "Teléfono"),
                    el("th", { scope: "col" }, "Estado"),
                    el("th", { scope: "col" }, el("span", { class: "oculto-visual" }, "Acciones")))),
                cuerpo)));

    async function cargar() {
        try {
            personas = await api(`/api/autorizados${incluirInactivos ? "?incluirInactivos=true" : ""}`);
            aviso.hidden = true;
            const activas = personas.filter((p) => p.activa).length;
            conteo.textContent = `${activas} ${activas === 1 ? "persona autorizada" : "personas autorizadas"}. Cada una tiene su PIN para la salida.`;
            cuerpo.replaceChildren(...(personas.length === 0
                ? [filaMensaje("Todavía no hay nadie autorizado. Agrega a los tutores y a quien más pueda recoger a cada niño.")]
                : personas.map(fila)));
        } catch (e) {
            aviso.textContent = e.message;
            aviso.hidden = false;
        }
    }

    function fila(p) {
        return el("tr", { class: p.activa ? null : "inactivo" },
            el("td", { class: "principal" }, p.nombre,
                p.parentesco && el("span", { class: "secundario" }, ` · ${p.parentesco}`)),
            el("td", { "data-etiqueta": "Puede recoger a" },
                p.alumnos.length === 0 ? el("span", { class: "secundario" }, "Nadie") : p.alumnos.map((a) => a.nombre).join(", ")),
            el("td", { "data-etiqueta": "Teléfono" }, p.telefono ?? el("span", { class: "secundario" }, "—")),
            el("td", { "data-etiqueta": "Estado" }, el("div", { class: "etiquetas" },
                !p.activa ? el("span", { class: "etiqueta neutra" }, "Dado de baja")
                    : p.vencida ? el("span", { class: "etiqueta alerta" }, `Venció el ${fecha(p.vigenteHasta)}`)
                    : el("span", { class: "etiqueta ok" }, p.vigenteHasta ? `Hasta el ${fecha(p.vigenteHasta)}` : "Autorizada"),
                p.bloqueada && el("span", { class: "etiqueta peligro" }, "PIN bloqueado"))),
            el("td", { class: "acciones" },
                el("button", { type: "button", class: "boton boton-enlace", "aria-label": `Editar a ${p.nombre}`, onclick: () => abrirFormulario(p) }, "Editar")));
    }

    // ---------- Formulario ----------

    async function abrirFormulario(persona) {
        cerrarFormulario?.();
        const editando = persona != null;

        const selectorTutor = el("select", { id: "a-tutor" }, el("option", { value: "" }, "Cargando tutores…"));
        const tutor = campo("a-tutor", "¿Es uno de los tutores?", selectorTutor,
            { opcional: true, ayuda: "Si lo eliges, se llenan sus datos y se marcan sus hijos." });
        const nombre = campo("a-nombre", "Nombre completo",
            el("input", { id: "a-nombre", autocomplete: "off", value: persona?.nombre ?? "" }), { ancho: true });
        const parentesco = campo("a-parentesco", "Parentesco",
            el("input", { id: "a-parentesco", autocomplete: "off", placeholder: "Abuela, chofer…", value: persona?.parentesco ?? "" }), { opcional: true });
        const telefono = campo("a-telefono", "Teléfono",
            el("input", { id: "a-telefono", type: "tel", autocomplete: "off", value: persona?.telefono ?? "" }), { opcional: true });
        const vigencia = campo("a-vigencia", "Autorizada hasta",
            el("input", { id: "a-vigencia", type: "date", value: persona?.vigenteHasta ?? "" }),
            { opcional: true, ayuda: "Para permisos temporales (por ejemplo, solo esta semana). Vacío = sin fecha límite." });
        const tarjeta = campo("a-tarjeta", "Tarjeta NFC",
            el("input", { id: "a-tarjeta", autocomplete: "off", placeholder: "04A1B2C3", value: persona?.uidNfc ?? "" }),
            { opcional: true, ancho: true, ayuda: "Para recoger en la terminal: acerca su tarjeta, teclea su PIN y el niño acerca su pulsera. Sin tarjeta, se entrega desde «Recogidas»." });
        tarjeta.nodo.append(botonLeerTerminal(tarjeta.input));

        const buscador = el("input", { type: "search", class: "buscador", placeholder: "Buscar alumno", "aria-label": "Buscar alumno" });
        const contador = el("p", { class: "ayuda-campo" });
        const listaAlumnos = el("div", { class: "lista-casillas", role: "group", "aria-label": "Alumnos que puede recoger" },
            el("p", { class: "secundario" }, "Cargando alumnos…"));
        const elegidos = new Set((persona?.alumnos ?? []).map((a) => a.id));
        let alumnos = [];
        let tutores = [];

        const avisoForm = el("div", { class: "aviso aviso-error", role: "alert", hidden: true });
        const botonGuardar = el("button", { type: "submit", class: "boton boton-primario" }, editando ? "Guardar cambios" : "Agregar y ver su PIN");
        const acciones = !editando ? null : el("div", { class: "busqueda-acciones", style: "margin:0" },
            persona.activa && el("button", { type: "button", class: "boton boton-sutil", onclick: nuevoPin }, "Generar PIN nuevo"),
            persona.activa
                ? el("button", { type: "button", class: "boton boton-peligro", onclick: darDeBaja }, "Dar de baja")
                : el("button", { type: "button", class: "boton boton-sutil", onclick: reactivar }, "Reactivar"));

        const { cerrar } = crearCajon({
            titulo: editando ? persona.nombre : "Agregar persona autorizada",
            subtitulo: "Quién puede recoger y a qué alumnos.",
            contenido: [
                avisoForm,
                editando && persona.bloqueada && el("div", { class: "aviso aviso-info" },
                    "Su PIN está bloqueado por intentos fallidos. Se desbloquea solo en 15 min, o genera un PIN nuevo."),
                el("div", { class: "grupo-campos" }, tutor.nodo, nombre.nodo, parentesco.nodo, telefono.nodo, vigencia.nodo, tarjeta.nodo),
                el("div", { class: "separador-form" },
                    el("h3", {}, "Puede recoger a"),
                    el("p", {}, "Marca a los alumnos que esta persona puede llevarse.")),
                buscador, contador, listaAlumnos,
            ],
            pie: [
                acciones,
                el("div", { class: "derecha" },
                    el("button", { type: "button", class: "boton boton-sutil", onclick: () => cerrar() }, "Cancelar"),
                    botonGuardar),
            ],
            alEnviar: guardar,
            alCerrar: () => { cerrarFormulario = null; },
        });
        cerrarFormulario = cerrar;
        nombre.input.focus();
        buscador.addEventListener("input", dibujarAlumnos);

        selectorTutor.addEventListener("change", () => {
            const t = tutores.find((x) => String(x.id) === selectorTutor.value);
            if (!t) return;
            nombre.input.value = [t.nombres, t.apellidoPaterno, t.apellidoMaterno].filter(Boolean).join(" ");
            if (t.telefono) telefono.input.value = t.telefono;
            const hijo = t.hijos.find((h) => h.parentesco);
            if (hijo && !parentesco.input.value) parentesco.input.value = hijo.parentesco;
            for (const h of t.hijos) if (h.puedeRecoger !== false) elegidos.add(h.alumnoId);
            dibujarAlumnos();
        });

        try {
            [alumnos, tutores] = await Promise.all([api("/api/alumnos"), api("/api/tutores")]);
            selectorTutor.replaceChildren(el("option", { value: "" }, "No es tutor registrado"),
                ...tutores.map((t) => el("option", { value: t.id }, `${t.nombres} ${t.apellidoPaterno}`)));
            selectorTutor.value = persona?.tutorId ?? "";
            dibujarAlumnos();
        } catch (e) {
            mostrarAviso(`No se pudieron cargar las opciones: ${e.message}`);
        }

        function dibujarAlumnos() {
            contador.textContent = elegidos.size === 1 ? "1 alumno marcado" : `${elegidos.size} alumnos marcados`;
            if (alumnos.length === 0) {
                listaAlumnos.replaceChildren(el("p", { class: "secundario" }, "No hay alumnos activos."));
                return;
            }
            const texto = normalizar(buscador.value);
            const visibles = alumnos.filter((a) => !texto || normalizar(`${a.nombres} ${a.apellidoPaterno} ${a.apellidoMaterno ?? ""} ${a.grupo?.nombre ?? ""}`).includes(texto));
            listaAlumnos.replaceChildren(...visibles.map((a) => {
                const casilla = el("input", { type: "checkbox", checked: elegidos.has(a.id) });
                casilla.addEventListener("change", () => {
                    if (casilla.checked) elegidos.add(a.id); else elegidos.delete(a.id);
                    contador.textContent = elegidos.size === 1 ? "1 alumno marcado" : `${elegidos.size} alumnos marcados`;
                });
                return el("label", { class: "casilla" }, casilla,
                    `${a.apellidoPaterno} ${a.apellidoMaterno ?? ""}, ${a.nombres}`.replace(" ,", ","),
                    a.grupo && el("span", { class: "etiqueta neutra" }, a.grupo.nombre));
            }));
        }

        async function guardar(evento) {
            evento.preventDefault();
            avisoForm.hidden = true;
            for (const c of [nombre, parentesco, telefono, vigencia, tarjeta]) c.limpiar();
            botonGuardar.disabled = true;
            try {
                const datos = {
                    nombre: nombre.input.value.trim(),
                    parentesco: parentesco.input.value.trim() || null,
                    telefono: telefono.input.value.trim() || null,
                    tutorId: selectorTutor.value ? Number(selectorTutor.value) : null,
                    vigenteHasta: vigencia.input.value || null,
                    uidNfc: tarjeta.input.value.trim() || null,
                    alumnoIds: [...elegidos],
                };
                if (editando) {
                    await api(`/api/autorizados/${persona.id}`, { metodo: "PUT", cuerpo: datos });
                    cerrar();
                    avisoBreve("Cambios guardados");
                } else {
                    const r = await api("/api/autorizados", { metodo: "POST", cuerpo: datos });
                    cerrar();
                    mostrarPin(r);
                }
                cargar();
            } catch (e) {
                const errores = e.datos?.errors ?? {};
                const de = (k) => errores[k] ?? errores[k.charAt(0).toUpperCase() + k.slice(1)];
                if (de("nombre")) nombre.ponerError(de("nombre").join(" "));
                else if (de("telefono")) telefono.ponerError(de("telefono").join(" "));
                else if (de("parentesco")) parentesco.ponerError(de("parentesco").join(" "));
                else if (/tarjeta|UID|hexadecimal/i.test(e.message)) tarjeta.ponerError(e.message);
                else mostrarAviso(e.message);
            } finally {
                botonGuardar.disabled = false;
            }
        }

        async function nuevoPin() {
            const ok = await confirmar({
                titulo: `¿Generar un PIN nuevo para ${persona.nombre}?`,
                mensaje: "El PIN anterior deja de servir. Entrégale el nuevo.",
                aceptar: "Generar PIN nuevo",
            });
            if (!ok) return;
            try {
                const r = await api(`/api/autorizados/${persona.id}/pin`, { metodo: "POST" });
                cerrar();
                mostrarPin(r);
                cargar();
            } catch (e) { mostrarAviso(e.message); }
        }

        async function darDeBaja() {
            const ok = await confirmar({
                titulo: `¿Dar de baja a ${persona.nombre}?`,
                mensaje: "Ya no podrá recoger a ningún alumno. No se borra: puedes reactivarla.",
                aceptar: "Dar de baja",
                peligro: true,
            });
            if (!ok) return;
            await accion(() => api(`/api/autorizados/${persona.id}`, { metodo: "DELETE" }), "Persona dada de baja");
        }

        async function reactivar() {
            await accion(() => api(`/api/autorizados/${persona.id}/reactivar`, { metodo: "POST" }), "Persona reactivada");
        }

        async function accion(llamada, mensaje) {
            try {
                await llamada();
                cerrar();
                avisoBreve(mensaje);
                cargar();
            } catch (e) { mostrarAviso(e.message); }
        }

        function mostrarAviso(texto) {
            avisoForm.textContent = texto;
            avisoForm.hidden = false;
        }
    }

    cargar();
    return () => cerrarFormulario?.();
}

// Hoja con el PIN, lista para imprimir. Solo se ve aquí: la API no lo guarda en claro.
function mostrarPin({ autorizado: p, pin }) {
    const cerrar = () => {
        document.body.classList.remove("con-impresion");
        zona.remove();
    };
    const zona = el("div", { class: "zona-impresion", role: "dialog", "aria-modal": "true", "aria-labelledby": "pin-titulo" },
        el("div", { class: "invitacion" },
            el("div", { class: "invitacion-marca" }, logo(30), "SafeBand"),
            el("h2", { id: "pin-titulo" }, "PIN para recoger"),
            el("p", {}, `Para: ${p.nombre}${p.parentesco ? ` (${p.parentesco})` : ""}`),
            el("p", { class: "invitacion-etiqueta" }, "Tu PIN"),
            el("p", { class: "invitacion-codigo" }, pin),
            el("p", { class: "invitacion-vence" }, p.vigenteHasta ? `Autorizado hasta el ${fecha(p.vigenteHasta)}.` : "Sin fecha límite."),
            el("p", {}, "Puedes recoger a: ", el("strong", {}, p.alumnos.map((a) => a.nombre).join(", "))),
            el("p", { class: "invitacion-nota" },
                "A la salida, dile este PIN a la persona de la escuela que te entrega al niño. ",
                "No lo compartas: con él se puede recoger a los niños de esta lista."),
            el("div", { class: "invitacion-botones no-imprimir" },
                el("button", { type: "button", class: "boton boton-sutil", onclick: cerrar }, "Cerrar"),
                el("button", { type: "button", class: "boton boton-primario", onclick: () => window.print() }, "Imprimir")),
            el("p", { class: "ayuda-campo no-imprimir" },
                "Este PIN no se podrá volver a ver al cerrar esta ventana. Si se pierde, genera uno nuevo.")));
    zona.addEventListener("keydown", (e) => { if (e.key === "Escape") cerrar(); });
    document.body.classList.add("con-impresion");
    document.body.append(zona);
    zona.querySelector(".boton-primario").focus();
}

function fecha(iso) {
    const [a, m, d] = iso.split("-").map(Number);
    return new Date(a, m - 1, d).toLocaleDateString("es-MX", { day: "numeric", month: "long", year: "numeric" });
}

function filaMensaje(texto) {
    return el("tr", {}, el("td", { class: "vacio", colspan: 5 }, texto));
}
