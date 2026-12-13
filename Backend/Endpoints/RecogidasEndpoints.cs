using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SafeBand.api.Contracts;
using SafeBand.api.Data;
using SafeBand.api.Models;
using SafeBand.api.Servicios;

namespace SafeBand.api.Endpoints;

// Entrega de alumnos a la salida. Cualquier personal (director o maestro) entrega, con el PIN de la
// persona autorizada. Cada intento queda registrado, también los rechazados.
public static class RecogidasEndpoints
{
    public static void MapRecogidas(this WebApplication app)
    {
        var g = app.MapGroup("/api/recogidas").WithTags("Recogida").RequireAuthorization();

        g.MapGet("/", Listar)
            .WithSummary("Historial de recogidas (?desde=&hasta=&alumnoId=; por defecto hoy). El padre solo ve las entregas de sus hijos");
        g.MapGet("/hoy", Hoy).RequireAuthorization(Politicas.Personal)
            .WithSummary("Todos los alumnos activos con su recogida de hoy (o null) y quién puede recogerlos");
        g.MapPost("/", Entregar).RequireAuthorization(Politicas.Personal)
            .WithSummary("Entrega a un alumno: valida que la persona esté autorizada y su PIN (5 fallos = 15 min bloqueada)");
    }

    // GET /api/recogidas?desde=&hasta=&alumnoId=
    private static async Task<IResult> Listar(ClaimsPrincipal yo, UserManager<Usuario> usuarios, AppDbContext db, IConfiguration config,
        DateTimeOffset? desde, DateTimeOffset? hasta, int? alumnoId)
    {
        var (inicioHoy, finHoy) = Recogidas.Hoy(config);
        var desdeUtc = desde?.UtcDateTime ?? inicioHoy;
        var hastaUtc = hasta?.UtcDateTime ?? finHoy;

        var q = db.Recogidas.AsNoTracking().Where(r => r.Hora >= desdeUtc && r.Hora < hastaUtc);
        if (alumnoId is int id) q = q.Where(r => r.AlumnoId == id);
        if (!yo.IsInRole(Roles.Administrador) && !yo.IsInRole(Roles.Maestro))
        {
            var tutorId = (await usuarios.GetUserAsync(yo))?.TutorId;
            q = q.Where(r => r.Resultado == ResultadoRecogida.Entregado
                && tutorId != null && r.Alumno.Tutores.Any(t => t.TutorId == tutorId));
        }
        return Results.Ok(await Proyectar(q.OrderByDescending(r => r.Hora).Take(500)).ToListAsync());
    }

    // GET /api/recogidas/hoy
    private static async Task<IResult> Hoy(AppDbContext db, IConfiguration config)
    {
        var (inicio, fin) = Recogidas.Hoy(config);
        var hoy = Recogidas.FechaLocal(config);
        var ahora = DateTime.UtcNow;

        var alumnos = await db.Alumnos.AsNoTracking().Where(a => a.Activo)
            .OrderBy(a => a.Nombres).ThenBy(a => a.ApellidoPaterno)
            .Select(a => new
            {
                a.Id,
                Nombre = a.Nombres + " " + a.ApellidoPaterno,
                Grupo = a.Grupo != null && a.Grupo.Activo ? a.Grupo.Nombre : null,
                Autorizados = db.AutorizacionesRecogida
                    .Where(x => x.AlumnoId == a.Id && x.Persona.Activa && (x.Persona.VigenteHasta == null || x.Persona.VigenteHasta >= hoy))
                    .OrderBy(x => x.Persona.Nombre)
                    .Select(x => new AutorizadoBreve(x.PersonaId, x.Persona.Nombre, x.Persona.Parentesco, x.Persona.BloqueadaHasta > ahora))
                    .ToList(),
            })
            .ToListAsync();

        var entregas = (await Proyectar(db.Recogidas.AsNoTracking()
                .Where(r => r.Resultado == ResultadoRecogida.Entregado && r.Hora >= inicio && r.Hora < fin))
            .ToListAsync())
            .GroupBy(r => r.AlumnoId)
            .ToDictionary(gr => gr.Key, gr => gr.OrderBy(r => r.Hora).First());

        return Results.Ok(alumnos.Select(a => new AlumnoParaRecoger(a.Id, a.Nombre, a.Grupo,
            entregas.GetValueOrDefault(a.Id), a.Autorizados)));
    }

    // POST /api/recogidas { alumnoId, personaId, pin }
    private static async Task<IResult> Entregar(EntregarRequest req, ClaimsPrincipal yo, UserManager<Usuario> usuarios,
        AppDbContext db, IConfiguration config, TelegramServicio telegram, HttpRequest http)
    {
        var alumno = await db.Alumnos.FirstOrDefaultAsync(a => a.Id == req.AlumnoId && a.Activo);
        if (alumno is null) return Results.NotFound(new { error = $"No existe el alumno {req.AlumnoId} o está dado de baja." });
        var persona = await db.PersonasAutorizadas.Include(p => p.Alumnos).FirstOrDefaultAsync(p => p.Id == req.PersonaId && p.Activa);
        if (persona is null) return Results.NotFound(new { error = "Esa persona no existe o está dada de baja." });

        var r = await Recogidas.Entregar(db, config, alumno, persona, req.Pin!, usuarios.GetUserId(yo), null);
        if (r.Error is not null) return Results.Json(new { error = r.Error }, statusCode: r.Estado);

        var hecha = await Proyectar(db.Recogidas.AsNoTracking().Where(x => x.Id == r.RecogidaId)).FirstAsync();
        await Avisos.Recogida(db, telegram, config, hecha, $"{http.Scheme}://{http.Host}/");
        return Results.Created($"/api/recogidas/{hecha.Id}", hecha);
    }

    public static IQueryable<RecogidaResponse> Proyectar(IQueryable<Recogida> q) =>
        q.Select(r => new RecogidaResponse(
            r.Id, r.AlumnoId, r.Alumno.Nombres + " " + r.Alumno.ApellidoPaterno,
            r.Alumno.Grupo != null ? r.Alumno.Grupo.Nombre : null,
            r.PersonaId, r.Persona != null ? r.Persona.Nombre : null, r.Persona != null ? r.Persona.Parentesco : null,
            DateTime.SpecifyKind(r.Hora, DateTimeKind.Utc), r.Resultado,
            r.RegistradaPor != null ? r.RegistradaPor.NombreMostrar : "Terminal " + r.Terminal));
}
