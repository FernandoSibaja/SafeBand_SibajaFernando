using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SafeBand.api.Data;
using SafeBand.api.Models;

namespace SafeBand.api.Servicios;

// Reglas de las alertas. Cada una se queda abierta hasta que se cierra sola (la pulsera vuelve a la normalidad)
// o alguien de la escuela la desactiva desde la página. Después de desactivarla desde la página, la misma
// alerta no se vuelve a abrir hasta que la pulsera haya vuelto a la normalidad al menos una vez.
//   SOS:             bit SOS → abre; bit sosCancelado → cierra.
//   Pulsera quitada: Puesta = false durante Alertas:SegundosQuitada (30 s) → abre; Puesta = true → cierra.
//   Sin señal:       en horario de clases, sin lecturas por Alertas:MinutosSinSenal (5 min) → abre (RevisorAlertas);
//                    cualquier lectura nueva → cierra. No se abre si ya lo entregaron hoy (recogida).
//   Salida sin recogida: igual que sin señal, pero lo último fue una zona de Entrada o Perímetro y nadie lo ha
//                    entregado. Se cierra con una lectura nueva o al registrar su recogida.
public static class Alertas
{
    /// <summary>
    /// Varios nodos mandan la misma lectura casi al mismo tiempo: con el candado solo uno a la vez
    /// revisa y guarda alertas, así no se abren dos iguales.
    /// </summary>
    public static readonly SemaphoreSlim Candado = new(1, 1);

    private static readonly TimeSpan VentanaQuitada = TimeSpan.FromMinutes(10);

    public static async Task<List<Alerta>> ProcesarLectura(AppDbContext db, IConfiguration config, int alumnoId, int zonaId,
        bool puesta, bool sos, bool sosCancelado, DateTime ahora)
    {
        var nuevas = new List<Alerta>();
        var abiertas = await db.Alertas.Where(a => a.AlumnoId == alumnoId && a.Fin == null).ToListAsync();
        Alerta? Abierta(TipoAlerta tipo) => abiertas.FirstOrDefault(a => a.Tipo == tipo);

        Cerrar(Abierta(TipoAlerta.SinSenal), ahora);
        Cerrar(Abierta(TipoAlerta.SalidaSinRecogida), ahora);

        var sosAbierta = Abierta(TipoAlerta.Sos);
        if (sosCancelado) Cerrar(sosAbierta, ahora);
        else if (sos && sosAbierta is null && await Rearmada(db, alumnoId, TipoAlerta.Sos, l => !l.Sos))
            nuevas.Add(Abrir(db, TipoAlerta.Sos, alumnoId, zonaId, ahora));

        var quitada = Abierta(TipoAlerta.PulseraQuitada);
        if (puesta) Cerrar(quitada, ahora);
        else if (quitada is null && await Rearmada(db, alumnoId, TipoAlerta.PulseraQuitada, l => l.Puesta))
        {
            var desde = await QuitadaDesde(db, alumnoId, ahora) ?? ahora;
            if (ahora - desde >= TimeSpan.FromSeconds(config.GetValue("Alertas:SegundosQuitada", 30)))
                nuevas.Add(Abrir(db, TipoAlerta.PulseraQuitada, alumnoId, zonaId, desde));
        }
        return nuevas;
    }

    /// <summary>Abre "Sin señal" a los niños que hoy sí se detectaron y llevan varios minutos sin lecturas.</summary>
    public static async Task<List<Alerta>> RevisarSinSenal(AppDbContext db, IConfiguration config, DateTime ahora)
    {
        var local = HoraEscuela.Local(ahora, config);
        if (!Horarios.EsDiaDeClases(local.DayOfWeek)) return [];
        // Cada niño se vigila en su horario de hoy (el normal o el que capturó su padre)
        var escuela = await Horarios.DeLaEscuela(db, config);
        var hora = TimeOnly.FromDateTime(local);
        if (hora < escuela.Abre || hora >= escuela.Cierra) return [];

        var inicioDia = HoraEscuela.Utc(local.Date, config);
        var limite = ahora.AddMinutes(-config.GetValue("Alertas:MinutosSinSenal", 5));

        var perdidos = await db.Alumnos.AsNoTracking()
            .Where(a => a.Activo)
            // Una pulsera del día solo cuenta desde que se la dieron a este niño (antes pudo traerla otro)
            .Select(a => new { a.Id, Ultima = a.Pulseras
                .Where(p => p.Activa && (p.AsignadaDesde == null || p.UltimaLectura >= p.AsignadaDesde))
                .Max(p => p.UltimaLectura) })
            .Where(x => x.Ultima >= inicioDia && x.Ultima < limite
                && !db.Alertas.Any(al => al.AlumnoId == x.Id
                    && (al.Tipo == TipoAlerta.SinSenal || al.Tipo == TipoAlerta.SalidaSinRecogida)
                    && (al.Fin == null || al.Inicio >= x.Ultima)))
            .ToListAsync();
        if (perdidos.Count == 0) return [];

        var especiales = await Horarios.Especiales(db, escuela, local.DayOfWeek, perdidos.Select(p => p.Id));
        perdidos = perdidos.Where(p =>
        {
            var (entrada, salida) = especiales.TryGetValue(p.Id, out var h) ? h : (escuela.Entrada, escuela.Salida);
            return hora >= entrada && hora < salida;
        }).ToList();

        // Al que ya entregaron es normal que deje de detectarse
        var recogidos = await Recogidas.RecogidosHoy(db, config, ahora);

        var nuevas = new List<Alerta>();
        foreach (var p in perdidos.Where(p => !recogidos.Contains(p.Id)))
        {
            var zona = await db.LecturasBle.AsNoTracking()
                .Where(l => l.AlumnoId == p.Id)
                .OrderByDescending(l => l.Timestamp)
                .Select(l => new { l.Nodo.ZonaId, l.Nodo.Zona.Tipo })
                .FirstOrDefaultAsync();
            // Si lo último fue la entrada o el perímetro, probablemente salió de la escuela sin que nadie lo entregara
            var salio = zona?.Tipo is TipoZona.Entrada or TipoZona.Perimetro;
            nuevas.Add(Abrir(db, salio ? TipoAlerta.SalidaSinRecogida : TipoAlerta.SinSenal, p.Id, zona?.ZonaId, p.Ultima!.Value));
        }
        return nuevas;
    }

    public static async Task<HashSet<int>> ConSosActivo(AppDbContext db) =>
        (await db.Alertas.AsNoTracking()
            .Where(a => a.Tipo == TipoAlerta.Sos && a.Fin == null)
            .Select(a => a.AlumnoId)
            .ToListAsync())
        .ToHashSet();

    private static Alerta Abrir(AppDbContext db, TipoAlerta tipo, int alumnoId, int? zonaId, DateTime inicio)
    {
        var nueva = new Alerta { Tipo = tipo, AlumnoId = alumnoId, ZonaId = zonaId, Inicio = inicio };
        db.Alertas.Add(nueva);
        return nueva;
    }

    private static void Cerrar(Alerta? alerta, DateTime ahora)
    {
        if (alerta is null) return;
        alerta.Fin = ahora;
        alerta.DesactivadaDesde = OrigenDesactivacion.Pulsera;
    }

    /// <summary>¿Puede volver a abrirse? Sí, si nunca se cerró o si desde la última vez hubo una lectura "normal".</summary>
    private static async Task<bool> Rearmada(AppDbContext db, int alumnoId, TipoAlerta tipo, Expression<Func<LecturaBle, bool>> normal)
    {
        var ultimoFin = await db.Alertas
            .Where(a => a.AlumnoId == alumnoId && a.Tipo == tipo && a.Fin != null)
            .MaxAsync(a => a.Fin);
        return ultimoFin is null
            || await db.LecturasBle.Where(l => l.AlumnoId == alumnoId && l.Timestamp > ultimoFin).AnyAsync(normal);
    }

    /// <summary>Primera lectura con la pulsera quitada desde la última vez que estuvo puesta (de los últimos 10 min).</summary>
    private static async Task<DateTime?> QuitadaDesde(AppDbContext db, int alumnoId, DateTime ahora)
    {
        var ventana = ahora - VentanaQuitada;
        var puestaHasta = await db.LecturasBle
            .Where(l => l.AlumnoId == alumnoId && l.Puesta && l.Timestamp > ventana)
            .MaxAsync(l => (DateTime?)l.Timestamp) ?? ventana;
        return await db.LecturasBle
            .Where(l => l.AlumnoId == alumnoId && !l.Puesta && l.Timestamp > puestaHasta)
            .MinAsync(l => (DateTime?)l.Timestamp);
    }
}
