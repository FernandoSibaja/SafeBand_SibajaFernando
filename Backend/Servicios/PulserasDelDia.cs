using Microsoft.EntityFrameworkCore;
using SafeBand.api.Data;
using SafeBand.api.Models;

namespace SafeBand.api.Servicios;

/// <summary>
/// Pulseras del día: en la mañana el personal le da a cada niño cualquier pulsera libre de la caja;
/// al entregarlo (página o terminal) la pulsera se libera sola, y lo que quede asignado se libera
/// después de la salida de cada niño (Pulseras:LiberarMinutosDespuesSalida) para que nadie amanezca con la pulsera de ayer.
/// </summary>
public static class PulserasDelDia
{
    /// <summary>Asigna la pulsera al alumno. Devuelve el error (y su código) o null si quedó asignada.</summary>
    public static async Task<(int Estado, string Error)?> Asignar(AppDbContext db, Pulsera pulsera, Alumno alumno,
        string? usuarioId, DateTime ahora)
    {
        if (!pulsera.DelDia)
            return (400, $"La pulsera {pulsera.IdentificadorBle} es fija de un niño, no del día.");
        if (!pulsera.Activa)
            return (400, $"La pulsera {pulsera.IdentificadorBle} está dada de baja.");
        if (!alumno.Activo)
            return (400, $"{alumno.Nombres} {alumno.ApellidoPaterno} está dado de baja.");
        if (pulsera.AlumnoId == alumno.Id)
            return (409, $"{alumno.Nombres} ya trae la pulsera {pulsera.IdentificadorBle}.");
        if (pulsera.AlumnoId is not null)
        {
            var quien = await db.Alumnos.Where(a => a.Id == pulsera.AlumnoId)
                .Select(a => a.Nombres + " " + a.ApellidoPaterno).FirstAsync();
            return (409, $"La pulsera {pulsera.IdentificadorBle} ya la trae {quien}. Quítasela primero o toma otra.");
        }

        var otra = await db.Pulseras.Where(p => p.AlumnoId == alumno.Id && p.Activa)
            .Select(p => new { p.IdentificadorBle, p.DelDia }).FirstOrDefaultAsync();
        if (otra is not null)
            return (409, otra.DelDia
                ? $"{alumno.Nombres} ya trae la pulsera {otra.IdentificadorBle} hoy. Quítasela primero si la vas a cambiar."
                : $"{alumno.Nombres} tiene su propia pulsera ({otra.IdentificadorBle}). Si la olvidó, pide a la dirección que se la quite en «Pulseras».");

        pulsera.AlumnoId = alumno.Id;
        pulsera.AsignadaDesde = ahora;
        db.AsignacionesPulsera.Add(new AsignacionPulsera
        {
            PulseraId = pulsera.Id, AlumnoId = alumno.Id, Inicio = ahora, AsignadaPorId = usuarioId,
        });
        return null;
    }

    /// <summary>Quita la pulsera del día al niño que la trae (no guarda los cambios).</summary>
    public static async Task Liberar(AppDbContext db, Pulsera pulsera, MotivoLiberacion motivo, string? usuarioId, DateTime ahora)
    {
        if (!pulsera.DelDia || pulsera.AlumnoId is null) return;

        var abierta = await db.AsignacionesPulsera
            .Where(a => a.PulseraId == pulsera.Id && a.Fin == null)
            .OrderByDescending(a => a.Inicio)
            .FirstOrDefaultAsync();
        if (abierta is not null)
        {
            abierta.Fin = ahora;
            abierta.Motivo = motivo;
            abierta.LiberadaPorId = usuarioId;
        }
        pulsera.AlumnoId = null;
        pulsera.AsignadaDesde = null;
    }

    /// <summary>Al entregar al niño: su pulsera del día regresa a la caja (no guarda los cambios).</summary>
    public static async Task LiberarDeAlumno(AppDbContext db, int alumnoId, MotivoLiberacion motivo, string? usuarioId, DateTime ahora)
    {
        var suyas = await db.Pulseras.Where(p => p.AlumnoId == alumnoId && p.DelDia).ToListAsync();
        foreach (var p in suyas) await Liberar(db, p, motivo, usuarioId, ahora);
    }

    /// <summary>
    /// Libera las que siguen asignadas de un día anterior, o de hoy cuando ya pasó la salida de ESE niño
    /// (la normal o la que capturó su padre) + Pulseras:LiberarMinutosDespuesSalida. Devuelve cuántas liberó.
    /// </summary>
    public static async Task<int> LiberarVencidas(AppDbContext db, IConfiguration config, DateTime ahora)
    {
        var asignadas = await db.Pulseras.Where(p => p.DelDia && p.AlumnoId != null).ToListAsync();
        if (asignadas.Count == 0) return 0;

        var local = HoraEscuela.Local(ahora, config);
        var inicioHoy = HoraEscuela.Utc(local.Date, config);
        var margen = TimeSpan.FromMinutes(config.GetValue("Pulseras:LiberarMinutosDespuesSalida", 120));
        var escuela = await Horarios.DeLaEscuela(db, config);
        var especiales = await Horarios.Especiales(db, escuela, local.DayOfWeek, asignadas.Select(p => p.AlumnoId!.Value));

        var vencidas = asignadas.Where(p =>
        {
            if (p.AsignadaDesde < inicioHoy) return true;   // se quedó de otro día
            var salida = especiales.TryGetValue(p.AlumnoId!.Value, out var h) ? h.Salida : escuela.Salida;
            return local.TimeOfDay >= salida.ToTimeSpan() + margen;
        }).ToList();
        foreach (var p in vencidas) await Liberar(db, p, MotivoLiberacion.FinDelDia, null, ahora);
        return vencidas.Count;
    }
}
