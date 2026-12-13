using Microsoft.EntityFrameworkCore;
using SafeBand.api.Data;
using SafeBand.api.Models;

namespace SafeBand.api.Servicios;

public static class Busquedas
{
    /// <summary>Lecturas que se juntan para el punto en vivo (los nodos mandan cada segundo): ~8 por nodo, promediadas.
    /// Con 3 s a veces solo llegaba un nodo (el HTTPS tarda) y el punto brincaba hacia él.</summary>
    public static readonly TimeSpan VentanaEnVivo = TimeSpan.FromSeconds(8);

    /// <summary>Inicia la búsqueda del alumno, o devuelve la que ya estaba activa.</summary>
    public static async Task<(Busqueda Busqueda, bool Nueva)> Iniciar(AppDbContext db, int alumnoId, OrigenBusqueda origen,
        string? usuarioId, DateTime ahora)
    {
        var activa = await db.Busquedas.FirstOrDefaultAsync(b => b.AlumnoId == alumnoId && b.Fin == null);
        if (activa is not null) return (activa, false);

        var nueva = new Busqueda { AlumnoId = alumnoId, Origen = origen, IniciadaPorId = usuarioId, Inicio = ahora };
        db.Busquedas.Add(nueva);
        return (nueva, true);
    }

    /// <summary>Identificadores BLE de las pulseras en búsqueda, separados por coma (para el encabezado X-Busqueda).</summary>
    public static async Task<string> PulserasActivas(AppDbContext db) =>
        string.Join(",", await db.Busquedas.AsNoTracking()
            .Where(b => b.Fin == null)
            .SelectMany(b => b.Alumno.Pulseras.Where(p => p.Activa).Select(p => p.IdentificadorBle))
            .Distinct()
            .ToListAsync());
}
