using Microsoft.EntityFrameworkCore;
using SafeBand.api.Contracts;
using SafeBand.api.Data;
using SafeBand.api.Models;

namespace SafeBand.api.Servicios;

public static class Detecciones
{

    public record Contexto(IReadOnlyDictionary<int, Ubicacion.ZonaInfo> Zonas, Ubicacion.Calibracion Calibracion,
        double? AnchoPlano, double? AltoPlano, HashSet<int> ConSos);


    public static async Task<Contexto> CargarContexto(AppDbContext db, IConfiguration config)
    {
        var calibracion = Ubicacion.Calibracion.De(config);

        var filas = await db.Zonas.AsNoTracking().Where(z => z.Activa)
            .Select(z => new { z.Id, z.Nombre, z.Tipo, z.Ubicacion, TieneNodos = z.Nodos.Any(n => n.Activo),
                z.PlanoX, z.PlanoY, z.PlanoAncho, z.PlanoAlto })
            .ToListAsync();
        var zonas = filas.ToDictionary(z => z.Id, z => new Ubicacion.ZonaInfo(z.Id, z.Nombre,
            z.Ubicacion ?? Zona.PorDefecto(z.Tipo), z.TieneNodos, z.PlanoX, z.PlanoY, z.PlanoAncho, z.PlanoAlto));

        var dibujadas = zonas.Values.Where(z => z.X is not null).ToList();
        double? ancho = dibujadas.Count == 0 ? null : dibujadas.Max(z => z.X!.Value + z.Ancho!.Value);
        double? alto = dibujadas.Count == 0 ? null : dibujadas.Max(z => z.Y!.Value + z.Alto!.Value);
        return new Contexto(zonas, calibracion, ancho, alto, await Alertas.ConSosActivo(db));
    }
    public static async Task<Dictionary<int, UltimaDeteccion>> Ultimas(AppDbContext db, List<int> alumnoIds, Contexto ctx)
    {
        if (alumnoIds.Count == 0) return [];
        var segundos = -2 * Ubicacion.Simultaneas.TotalSeconds;   // la ventana actual y la anterior (histéresis)
        var masRecientes = db.LecturasBle
            .Where(l => l.AlumnoId != null && alumnoIds.Contains(l.AlumnoId.Value))
            .GroupBy(l => l.AlumnoId)
            .Select(g => new { AlumnoId = g.Key, Max = g.Max(l => l.Timestamp) });
        var lecturas = db.LecturasBle.AsNoTracking()
            .Join(masRecientes, l => l.AlumnoId, m => m.AlumnoId, (l, m) => new { l, m.Max })
            .Where(x => x.l.Timestamp >= x.Max.AddSeconds(segundos))
            .Select(x => x.l);
        var filas = await Proyectar(lecturas).ToListAsync();

        var resultado = new Dictionary<int, UltimaDeteccion>();
        foreach (var grupo in filas.GroupBy(f => f.AlumnoId!.Value))
            resultado[grupo.Key] = Armar(grupo.Key, grupo.Select(ALectura).OrderBy(l => l.Hora).ToList(), Ubicacion.Simultaneas, ctx);
        return resultado;
    }
    /// <summary>ventana: cuántos segundos antes de la última lectura se juntan (30 s normal; 8 s en el modo búsqueda).
    /// Se lee el doble para comparar con la ventana anterior y no brincar de cuarto (Ubicacion.Estabilizar).</summary>
    public static async Task<UltimaDeteccion?> Ultima(AppDbContext db, int alumnoId, Contexto ctx, TimeSpan? ventana = null)
    {
        var horaUltima = await db.LecturasBle.AsNoTracking()
            .Where(l => l.AlumnoId == alumnoId)
            .MaxAsync(l => (DateTime?)l.Timestamp);
        if (horaUltima is null) return null;

        var v = ventana ?? Ubicacion.Simultaneas;
        return Armar(alumnoId, await Lecturas(db, alumnoId, horaUltima.Value - 2 * v, 400), v, ctx);
    }

    private static UltimaDeteccion Armar(int alumnoId, List<Ubicacion.Lectura> lecturas, TimeSpan ventana, Contexto ctx)
    {
        var corte = lecturas.Max(x => x.Hora) - ventana;
        var recientes = lecturas.Where(x => x.Hora >= corte).ToList();
        var previas = lecturas.Where(x => x.Hora < corte).ToList();
        var l = Ubicacion.MasFuerte(recientes);
        var d = Ubicacion.Decidir(recientes, ctx.Zonas, ctx.Calibracion, ctx.AnchoPlano, ctx.AltoPlano);
        if (previas.Count > 0)
            d = Ubicacion.Estabilizar(Ubicacion.Decidir(previas, ctx.Zonas, ctx.Calibracion, ctx.AnchoPlano, ctx.AltoPlano),
                d, recientes, ctx.Zonas);
        var p = d.Posicion;
        return new UltimaDeteccion(d.ZonaId, d.Zona, l.Rssi, l.Puesta, ctx.ConSos.Contains(alumnoId), l.BateriaBaja, l.Hora, d.Cerca, d.Metodo,
            p is null ? null : new PosicionEstimada(p.X, p.Y, p.Radio, p.Nodos));
    }

    public static async Task<List<(string Zona, DateTime Hora)>> ZonasPorMomento(
        AppDbContext db, int alumnoId, DateTime desde, int maximo, Contexto ctx)
    {
        var lecturas = await Lecturas(db, alumnoId, desde, maximo);
        return Ubicacion.Bloques(lecturas)
            .Select(b => (Ubicacion.Decidir(b, ctx.Zonas, ctx.Calibracion, ctx.AnchoPlano, ctx.AltoPlano).Zona, b.Max(l => l.Hora)))
            .ToList();
    }

    private static async Task<List<Ubicacion.Lectura>> Lecturas(AppDbContext db, int alumnoId, DateTime desde, int maximo = 200)
    {
        var filas = await Proyectar(db.LecturasBle.AsNoTracking()
                .Where(l => l.AlumnoId == alumnoId && l.Timestamp >= desde)
                .OrderBy(l => l.Timestamp)
                .Take(maximo))
            .ToListAsync();
        return filas.Select(ALectura).ToList();
    }
    private record FilaLectura(int? AlumnoId, DateTime Timestamp, int ZonaId, string Zona, int Rssi, int UmbralRssi,
        bool Puesta, bool Sos, bool BateriaBaja, int NodoId, double? PlanoX, double? PlanoY);

    private static IQueryable<FilaLectura> Proyectar(IQueryable<LecturaBle> q) =>
        q.Select(l => new FilaLectura(l.AlumnoId, l.Timestamp, l.Nodo.ZonaId, l.Nodo.Zona.Nombre, l.Rssi, l.Nodo.UmbralRssi,
            l.Puesta, l.Sos, l.BateriaBaja, l.NodoId, l.Nodo.PlanoX, l.Nodo.PlanoY));

    private static Ubicacion.Lectura ALectura(FilaLectura f) =>
        new(DateTime.SpecifyKind(f.Timestamp, DateTimeKind.Utc), f.ZonaId, f.Zona, f.Rssi, f.UmbralRssi,
            f.Puesta, f.Sos, f.BateriaBaja, f.NodoId, f.PlanoX, f.PlanoY);
}
