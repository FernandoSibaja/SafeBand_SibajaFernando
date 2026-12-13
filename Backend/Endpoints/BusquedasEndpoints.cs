using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SafeBand.api.Contracts;
using SafeBand.api.Data;
using SafeBand.api.Models;
using SafeBand.api.Servicios;

namespace SafeBand.api.Endpoints;

// Modo búsqueda. Quién: el director (cualquier alumno), el maestro titular (su grupo) y el padre (sus hijos).
// Terminarla: la escuela cualquiera; el padre solo la que él inició.
public static class BusquedasEndpoints
{
    public static void MapBusquedas(this WebApplication app)
    {
        var g = app.MapGroup("/api/busquedas").WithTags("Búsqueda").RequireAuthorization();

        g.MapGet("/", Listar).WithSummary("Búsquedas activas que le tocan a quien inició sesión");
        g.MapPost("/", Iniciar).WithSummary("Inicia el modo búsqueda de un alumno (o devuelve la que ya estaba activa)");
        g.MapGet("/{id:int}/en-vivo", EnVivo)
            .WithSummary("Punto triangulado con las lecturas de los últimos 8 s (estabilizado) y los nodos que oyen la pulsera (pedir cada segundo)");
        g.MapPost("/{id:int}/terminar", Terminar).WithSummary("Termina la búsqueda: los nodos vuelven a mandar cada 10 s");
    }

    // GET /api/busquedas
    private static async Task<IResult> Listar(ClaimsPrincipal yo, UserManager<Usuario> usuarios, AppDbContext db)
    {
        var u = await usuarios.GetUserAsync(yo);
        if (u is null) return Results.Unauthorized();
        var lista = await Visibles(db, yo, u).Where(b => b.Fin == null).OrderByDescending(b => b.Inicio).ToListAsync();
        return Results.Ok(lista.Select(b => Respuesta(b, yo, u)));
    }

    // POST /api/busquedas { alumnoId }
    private static async Task<IResult> Iniciar(IniciarBusquedaRequest req, ClaimsPrincipal yo, UserManager<Usuario> usuarios, AppDbContext db)
    {
        var u = await usuarios.GetUserAsync(yo);
        if (u is null) return Results.Unauthorized();

        var alumnoId = req.AlumnoId!.Value;
        var alumno = await db.Alumnos.AsNoTracking()
            .Where(a => a.Id == alumnoId && a.Activo)
            .Select(a => new { TienePulsera = a.Pulseras.Any(p => p.Activa) })
            .FirstOrDefaultAsync();
        if (alumno is null || !await PuedeVer(db, yo, u, alumnoId))
            return Results.NotFound(new { error = $"No existe el alumno {alumnoId} o no tienes acceso a él." });
        if (!alumno.TienePulsera)
            return Results.BadRequest(new { error = "El alumno no tiene una pulsera activa: no se puede buscar." });

        var (busqueda, nueva) = await Busquedas.Iniciar(db, alumnoId, OrigenBusqueda.Manual, u.Id, DateTime.UtcNow);
        if (nueva) await db.SaveChangesAsync();

        var completa = await Visibles(db, yo, u).FirstAsync(b => b.Id == busqueda.Id);
        return nueva
            ? Results.Created($"/api/busquedas/{busqueda.Id}", Respuesta(completa, yo, u))
            : Results.Ok(Respuesta(completa, yo, u));
    }

    // GET /api/busquedas/5/en-vivo
    private static async Task<IResult> EnVivo(int id, ClaimsPrincipal yo, UserManager<Usuario> usuarios, AppDbContext db, IConfiguration config)
    {
        var u = await usuarios.GetUserAsync(yo);
        if (u is null) return Results.Unauthorized();
        var b = await Visibles(db, yo, u).FirstOrDefaultAsync(x => x.Id == id);
        if (b is null) return Results.NotFound(new { error = $"No existe la búsqueda {id}." });

        var ctx = await Detecciones.CargarContexto(db, config);
        var ultima = await Detecciones.Ultima(db, b.AlumnoId, ctx, Busquedas.VentanaEnVivo);

        var nodos = new List<NodoQueLoOye>();
        if (ultima is not null)
        {
            var desde = ultima.Timestamp - Busquedas.VentanaEnVivo;
            var filas = await db.LecturasBle.AsNoTracking()
                .Where(l => l.AlumnoId == b.AlumnoId && l.Timestamp >= desde)
                .GroupBy(l => new { l.Nodo.Codigo, Zona = l.Nodo.Zona.Nombre, l.Nodo.PlanoX, l.Nodo.PlanoY })
                .Select(gr => new { gr.Key, Rssi = gr.Average(l => l.Rssi), Hora = gr.Max(l => l.Timestamp) })
                .ToListAsync();
            nodos = filas.OrderByDescending(f => f.Rssi)
                .Select(f => new NodoQueLoOye(f.Key.Codigo, f.Key.Zona, f.Key.PlanoX, f.Key.PlanoY, (int)Math.Round(f.Rssi),
                    Math.Round(Ubicacion.Distancia(f.Rssi, ctx.Calibracion), 1), DateTime.SpecifyKind(f.Hora, DateTimeKind.Utc)))
                .ToList();
        }
        return Results.Ok(new BusquedaEnVivoResponse(Respuesta(b, yo, u), ultima, nodos));
    }

    // POST /api/busquedas/5/terminar
    private static async Task<IResult> Terminar(int id, ClaimsPrincipal yo, UserManager<Usuario> usuarios, AppDbContext db)
    {
        var u = await usuarios.GetUserAsync(yo);
        if (u is null) return Results.Unauthorized();
        var b = await Visibles(db, yo, u, seguimiento: true).FirstOrDefaultAsync(x => x.Id == id);
        if (b is null) return Results.NotFound(new { error = $"No existe la búsqueda {id}." });
        if (b.Fin is not null) return Results.Conflict(new { error = "La búsqueda ya había terminado." });
        if (!PuedeTerminar(b, yo, u))
            return Results.Json(new { error = "Solo la escuela o quien la inició puede terminar esta búsqueda." },
                statusCode: StatusCodes.Status403Forbidden);

        b.Fin = DateTime.UtcNow;
        b.TerminadaPorId = u.Id;
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    /// <summary>Las búsquedas de los alumnos que le tocan a la cuenta (como las alertas).</summary>
    private static IQueryable<Busqueda> Visibles(AppDbContext db, ClaimsPrincipal yo, Usuario u, bool seguimiento = false)
    {
        IQueryable<Busqueda> q = db.Busquedas.Include(b => b.Alumno).ThenInclude(a => a.Pulseras).Include(b => b.IniciadaPor);
        if (!seguimiento) q = q.AsNoTracking();
        if (yo.IsInRole(Roles.Administrador)) return q;
        if (yo.IsInRole(Roles.Maestro))
            return q.Where(b => b.Alumno.Grupo != null && b.Alumno.Grupo.Activo && b.Alumno.Grupo.MaestroId == u.Id);
        return q.Where(b => u.TutorId != null && b.Alumno.Tutores.Any(t => t.TutorId == u.TutorId));
    }

    private static async Task<bool> PuedeVer(AppDbContext db, ClaimsPrincipal yo, Usuario u, int alumnoId)
    {
        if (yo.IsInRole(Roles.Administrador)) return true;
        if (yo.IsInRole(Roles.Maestro))
            return await db.Alumnos.AnyAsync(a => a.Id == alumnoId && a.Grupo != null && a.Grupo.Activo && a.Grupo.MaestroId == u.Id);
        return u.TutorId != null && await db.TutoresAlumnos.AnyAsync(t => t.TutorId == u.TutorId && t.AlumnoId == alumnoId);
    }

    private static bool PuedeTerminar(Busqueda b, ClaimsPrincipal yo, Usuario u) =>
        b.Fin is null && (yo.IsInRole(Roles.Administrador) || yo.IsInRole(Roles.Maestro) || b.IniciadaPorId == u.Id);

    private static BusquedaResponse Respuesta(Busqueda b, ClaimsPrincipal yo, Usuario u) => new(
        b.Id, b.AlumnoId, $"{b.Alumno.Nombres} {b.Alumno.ApellidoPaterno}",
        b.Alumno.Pulseras.Where(p => p.Activa).Select(p => p.IdentificadorBle).FirstOrDefault(),
        b.Origen, DateTime.SpecifyKind(b.Inicio, DateTimeKind.Utc), b.IniciadaPor?.NombreMostrar,
        b.Fin is null ? null : DateTime.SpecifyKind(b.Fin.Value, DateTimeKind.Utc), PuedeTerminar(b, yo, u));
}
