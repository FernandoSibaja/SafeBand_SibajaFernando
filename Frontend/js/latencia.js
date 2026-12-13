// ============================================================
// Medición de latencia del prototipo alfa (Taller 11).
// Sondea GET /api/lecturas sin pausa y anota cuándo aparece el dato esperado.
// Solo Administrador (es quien puede leer todas las lecturas).
// ============================================================
import { api } from "./api.js";

const $ = (id) => document.getElementById(id);
const ahora = () => performance.timeOrigin + performance.now();   // ms, reloj de esta PC
const hora = (t) => new Date(t).toLocaleTimeString("es-MX", { hour12: false }) + "." + String(Math.floor(t % 1000)).padStart(3, "0");

let alumnos = [];
let ultimoId = 0;               // id más alto ya visto
let rttProm = null;             // promedio móvil del tiempo de una consulta
const porNodo = new Map();      // "pulsera|nodo" -> timestamps (ms, hora de la API)
const resultados = cargarResultados();

let intentoSos = null;          // { inicio, marca, alumno }
let intentoBus = null;          // { inicio, alumno, busquedaId }

// ---------- sesión y alumnos ----------
async function arrancar() {
    try {
        const yo = await api("/api/auth/yo");
        const roles = yo.roles ?? (yo.rol ? [yo.rol] : []);
        $("sesion").textContent = `Sesión: ${yo.correo ?? yo.email ?? "activa"} (${roles.join(", ") || "sin rol"})`;
        $("sesion").className = "lat-estado ok";
    } catch (e) {
        $("sesion").innerHTML = 'Inicia sesión como <b>Administrador</b> en <a href="/">la página de SafeBand</a> y vuelve a abrir esta página.';
        $("sesion").className = "lat-estado mal";
        return;
    }
    alumnos = (await api("/api/alumnos")).filter((a) => a.activo && a.pulsera);
    $("alumno").innerHTML = alumnos.map((a) =>
        `<option value="${a.id}">${a.nombres} ${a.apellidoPaterno} · ${a.pulsera.identificadorBle}</option>`).join("")
        || "<option>No hay alumnos con pulsera</option>";
    const ini = await api("/api/lecturas?limit=1");
    ultimoId = ini.length ? ini[0].id : 0;
    pintar();
    sondear();
}

const alumnoElegido = () => alumnos.find((a) => String(a.id) === $("alumno").value);

// ---------- sondeo continuo ----------
async function sondear() {
    while (true) {
        const t0 = ahora();
        try {
            const lista = await api("/api/lecturas?limit=30");
            const t1 = ahora();
            const rtt = t1 - t0;
            rttProm = rttProm == null ? rtt : rttProm * 0.8 + rtt * 0.2;
            $("rtt").textContent = `${Math.round(rttProm)} ms`;
            // la lectura ya estaba en la BD en algún momento entre t0 y t1: se toma el punto medio
            const visto = (t0 + t1) / 2;
            const nuevas = lista.filter((l) => l.id > ultimoId).sort((a, b) => a.id - b.id);
            for (const l of nuevas) procesar(l, visto, rtt);
            if (nuevas.length) ultimoId = nuevas[nuevas.length - 1].id;
        } catch (e) {
            $("rtt").textContent = "sin conexión";
            await espera(1000);
        }
        await espera(100);
    }
}

function procesar(l, visto, rtt) {
    // intervalos por pulsera y nodo
    const k = `${l.pulsera}|${l.nodo}`;
    const ts = Date.parse(l.timestamp);
    const lista = porNodo.get(k) ?? [];
    const previo = lista.at(-1);
    lista.push(ts); if (lista.length > 12) lista.shift();
    porNodo.set(k, lista);
    pintarIntervalos();

    const a = alumnoElegido();
    if (!a || l.pulsera !== a.pulsera.identificadorBle) return;

    if (intentoSos && intentoSos.marca && l.sos) {
        agregar("SOS punta a punta", l, intentoSos.marca, visto, rtt);
        $("sos-estado").textContent = `Listo: ${Math.round(visto - intentoSos.marca)} ms`;
        intentoSos = null; $("sos-ya").disabled = true; $("sos-iniciar").disabled = false;
    }
    if (intentoBus && !intentoBus.medido && previo !== undefined && ts - previo <= 2500 && ts >= intentoBus.inicioApi) {
        agregar("Comando: modo búsqueda", l, intentoBus.inicio, visto, rtt);
        $("bus-estado").textContent = `El nodo ya manda cada segundo (${Math.round(visto - intentoBus.inicio)} ms). Termina la búsqueda cuando acabes.`;
        intentoBus.medido = true;
    }
}

// ---------- prueba 1: SOS ----------
$("sos-iniciar").onclick = () => {
    if (!alumnoElegido()) return;
    intentoSos = { marca: null };
    $("sos-ya").disabled = false; $("sos-iniciar").disabled = true;
    $("sos-estado").textContent = "Mantén el SOS y presiona Espacio cuando la pulsera lo confirme…";
    $("sos-ya").focus();
};
function marcar() {
    if (!intentoSos || intentoSos.marca) return;
    intentoSos.marca = ahora();
    $("sos-estado").textContent = `Marcado a las ${hora(intentoSos.marca)}. Esperando la lectura con SOS…`;
}
$("sos-ya").onclick = marcar;
document.addEventListener("keydown", (e) => {
    if (e.code === "Space" && intentoSos && !intentoSos.marca) { e.preventDefault(); marcar(); }
});

// ---------- prueba 2: comando remoto ----------
$("bus-iniciar").onclick = async () => {
    const a = alumnoElegido(); if (!a) return;
    const inicio = ahora();
    try {
        const b = await api("/api/busquedas", { metodo: "POST", cuerpo: { alumnoId: a.id } });
        intentoBus = { inicio, inicioApi: Date.parse(b.inicio) - 2000, busquedaId: b.id };
        $("bus-estado").textContent = `Comando enviado a las ${hora(inicio)} (búsqueda #${b.id}). Esperando lecturas cada segundo…`;
        $("bus-terminar").disabled = false; $("bus-iniciar").disabled = true;
    } catch (e) {
        $("bus-estado").textContent = e.message;
    }
};
$("bus-terminar").onclick = async () => {
    if (!intentoBus) return;
    try { await api(`/api/busquedas/${intentoBus.busquedaId}/terminar`, { metodo: "POST" }); } catch (e) { $("bus-estado").textContent = e.message; }
    $("bus-estado").textContent = "Búsqueda terminada: el nodo vuelve a la ventana de 10 s.";
    intentoBus = null; $("bus-terminar").disabled = true; $("bus-iniciar").disabled = false;
};

// ---------- resultados ----------
function agregar(prueba, l, evento, visto, rtt) {
    resultados.push({ prueba, pulsera: l.pulsera, nodo: l.nodo, evento, visto, ms: Math.round(visto - evento), resolucion: Math.round(rtt / 2) });
    guardarResultados(); pintar();
}

function pintar() {
    const tb = $("tabla");
    tb.innerHTML = resultados.length ? resultados.map((r, i) =>
        `<tr><td class="num">${i + 1}</td><td>${r.prueba}</td><td>${r.pulsera}</td><td>${r.nodo}</td>
         <td class="num">${hora(r.evento)}</td><td class="num">${hora(r.visto)}</td>
         <td class="num"><b>${r.ms} ms</b></td><td class="num">± ${r.resolucion} ms</td></tr>`).join("")
        : '<tr><td colspan="8" class="vacio">Todavía no hay intentos.</td></tr>';
    const grupos = {};
    for (const r of resultados) (grupos[r.prueba] ??= []).push(r.ms);
    $("resumen").innerHTML = Object.entries(grupos).map(([p, v]) => {
        const n = v.length, prom = v.reduce((s, x) => s + x, 0) / n;
        const de = Math.sqrt(v.reduce((s, x) => s + (x - prom) ** 2, 0) / Math.max(1, n - 1));
        return `<div>${p}<b>${Math.round(prom)} ms</b>n = ${n} · mín ${Math.min(...v)} · máx ${Math.max(...v)} · σ ${Math.round(de)}</div>`;
    }).join("");
}

function pintarIntervalos() {
    const a = alumnoElegido(); if (!a) return;
    const filas = [...porNodo.entries()].filter(([k]) => k.startsWith(a.pulsera.identificadorBle + "|")).map(([k, ts]) => {
        const d = ts.slice(1).map((t, i) => ((t - ts[i]) / 1000).toFixed(1));
        return `<div><b>${k.split("|")[1]}</b>: ${d.join(" · ") || "(una lectura)"} s</div>`;
    });
    $("intervalos").innerHTML = filas.join("") || "Sin lecturas de esta pulsera desde que se abrió la página.";
}

$("csv").onclick = () => {
    const cab = "numero,prueba,pulsera,nodo,evento_iso,disponible_iso,latencia_ms,resolucion_ms";
    const filas = resultados.map((r, i) => [i + 1, r.prueba, r.pulsera, r.nodo, new Date(r.evento).toISOString(),
        new Date(r.visto).toISOString(), r.ms, r.resolucion].join(","));
    const a = document.createElement("a");
    a.href = URL.createObjectURL(new Blob([[cab, ...filas].join("\n")], { type: "text/csv" }));
    a.download = "latencia_safeband.csv"; a.click();
};
$("borrar").onclick = () => { if (confirm("¿Borrar todos los resultados?")) { resultados.length = 0; guardarResultados(); pintar(); } };
$("alumno").onchange = pintarIntervalos;

function cargarResultados() { try { return JSON.parse(localStorage.getItem("latencia-safeband") ?? "[]"); } catch { return []; } }
function guardarResultados() { try { localStorage.setItem("latencia-safeband", JSON.stringify(resultados)); } catch { } }
const espera = (ms) => new Promise((r) => setTimeout(r, ms));

arrancar();
