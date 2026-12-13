using Microsoft.EntityFrameworkCore;
using SafeBand.api.Contracts;
using SafeBand.api.Data;
using SafeBand.api.Models;

namespace SafeBand.api.Endpoints;

public static class AlumnosEndpoints
{
    public static void MapAlumnos(this WebApplication app)
    {
        var grupo = app.MapGroup("/api/alumnos").WithTags("Alumnos")
            .RequireAuthorization(Politicas.SoloAdministrador);   // sin sesión → 401; sin rol → 403

        grupo.MapGet("/", Listar).WithSummary("Lista de alumnos (?incluirInactivos=true para ver también los dados de baja)");
        grupo.MapGet("/{id:int}", Obtener).WithSummary("Un alumno por su Id");
        grupo.MapPost("/", Crear).WithSummary("Da de alta un alumno (y opcionalmente le asigna una pulsera libre)");
        grupo.MapPut("/{id:int}", Editar).WithSummary("Edita los datos del alumno y su pulsera (pulseraId null = sin pulsera)");
        grupo.MapDelete("/{id:int}", DarDeBaja).WithSummary("Da de baja un alumno (no se borra: queda inactivo)");
        grupo.MapPost("/{id:int}/reactivar", Reactivar).WithSummary("Vuelve a activar un alumno dado de baja");
    }

    // GET /api/alumnos
    private static async Task<IResult> Listar(AppDbContext db, bool? incluirInactivos)
    {
        var q = db.Alumnos.AsNoTracking();
        if (incluirInactivos != true) q = q.Where(a => a.Activo);

        var alumnos = await Proyectar(q.OrderBy(a => a.ApellidoPaterno).ThenBy(a => a.Nombres)).ToListAsync();
        return Results.Ok(alumnos);
    }

    // GET /api/alumnos/5
    private static async Task<IResult> Obtener(int id, AppDbContext db)
    {
        var alumno = await Proyectar(db.Alumnos.AsNoTracking().Where(a => a.Id == id)).FirstOrDefaultAsync();
        return alumno is null
            ? Results.NotFound(new { error = $"No existe el alumno {id}." })
            : Results.Ok(alumno);
    }

    // POST /api/alumnos
    private static async Task<IResult> Crear(GuardarAlumnoRequest req, AppDbContext db)
    {
        var matricula = Limpiar(req.Matricula);
        if (matricula is not null && await db.Alumnos.AnyAsync(a => a.Matricula == matricula))
            return Results.Conflict(new { error = $"Ya existe un alumno con la matrícula '{matricula}'." });

        var (pulsera, error) = await ValidarPulsera(db, req.PulseraId, alumnoId: null);
        if (error is not null) return error;
        if (await ValidarGrupo(db, req.GrupoId) is { } errorGrupo) return errorGrupo;

        var alumno = new Alumno { FechaAlta = DateTime.UtcNow };
        Aplicar(alumno, req, matricula);
        db.Alumnos.Add(alumno);
        if (pulsera is not null) pulsera.Alumno = alumno;   

        await db.SaveChangesAsync();   

        var respuesta = await Proyectar(db.Alumnos.Where(a => a.Id == alumno.Id)).FirstAsync();
        return Results.Created($"/api/alumnos/{alumno.Id}", respuesta);
    }


    private static async Task<IResult> Editar(int id, GuardarAlumnoRequest req, AppDbContext db)
    {
        var alumno = await db.Alumnos.FindAsync(id);
        if (alumno is null)
            return Results.NotFound(new { error = $"No existe el alumno {id}." });

        var matricula = Limpiar(req.Matricula);
        if (matricula is not null && await db.Alumnos.AnyAsync(a => a.Matricula == matricula && a.Id != id))
            return Results.Conflict(new { error = $"Ya existe otro alumno con la matrícula '{matricula}'." });

        if (!alumno.Activo && req.PulseraId is not null)
            return Results.BadRequest(new { error = "No se puede asignar una pulsera a un alumno dado de baja. Reactívalo primero." });

        var (nueva, error) = await ValidarPulsera(db, req.PulseraId, alumnoId: id);
        if (error is not null) return error;
        if (alumno.GrupoId != req.GrupoId && await ValidarGrupo(db, req.GrupoId) is { } errorGrupo) return errorGrupo;

        Aplicar(alumno, req, matricula);

        // La pulsera fija que tenía y ya no es la elegida queda libre (la del día se maneja en «Pulseras del día»)
        var actuales = await db.Pulseras.Where(p => p.AlumnoId == id && p.Activa && !p.DelDia).ToListAsync();
        foreach (var p in actuales.Where(p => p.Id != req.PulseraId))
            p.AlumnoId = null;
        if (nueva is not null) nueva.AlumnoId = id;

        await db.SaveChangesAsync();
        return Results.NoContent();
    }


    private static async Task<IResult> DarDeBaja(int id, AppDbContext db)
    {
        var alumno = await db.Alumnos.FindAsync(id);
        if (alumno is null)
            return Results.NotFound(new { error = $"No existe el alumno {id}." });

        alumno.Activo = false;
        await db.SaveChangesAsync();
        return Results.NoContent();
    }


    private static async Task<IResult> Reactivar(int id, AppDbContext db)
    {
        var alumno = await db.Alumnos.FindAsync(id);
        if (alumno is null)
            return Results.NotFound(new { error = $"No existe el alumno {id}." });

        alumno.Activo = true;
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

   
    private static async Task<(Pulsera? pulsera, IResult? error)> ValidarPulsera(AppDbContext db, int? pulseraId, int? alumnoId)
    {
        if (pulseraId is null) return (null, null);

        var p = await db.Pulseras.Include(x => x.Alumno).FirstOrDefaultAsync(x => x.Id == pulseraId);
        if (p is null)
            return (null, Results.BadRequest(new { error = $"La pulsera {pulseraId} no existe." }));
        if (!p.Activa)
            return (null, Results.BadRequest(new { error = $"La pulsera {p.IdentificadorBle} está dada de baja." }));
        if (p.DelDia)
            return (null, Results.BadRequest(new { error = $"La pulsera {p.IdentificadorBle} es del día: se asigna cada mañana en «Pulseras del día»." }));
        if (p.AlumnoId is not null && p.AlumnoId != alumnoId)
            return (null, Results.Conflict(new
            {
                error = $"La pulsera {p.IdentificadorBle} ya es de {p.Alumno!.Nombres} {p.Alumno.ApellidoPaterno}. Quítasela primero."
            }));

        return (p, null);
    }

   
    private static async Task<IResult?> ValidarGrupo(AppDbContext db, int? grupoId) =>
        grupoId is null || await db.Grupos.AnyAsync(g => g.Id == grupoId && g.Activo)
            ? null
            : Results.BadRequest(new { error = $"El grupo {grupoId} no existe o está dado de baja." });

    private static void Aplicar(Alumno alumno, GuardarAlumnoRequest req, string? matricula)
    {
        alumno.Nombres = req.Nombres!.Trim();
        alumno.ApellidoPaterno = req.ApellidoPaterno!.Trim();
        alumno.ApellidoMaterno = Limpiar(req.ApellidoMaterno);
        alumno.FechaNacimiento = req.FechaNacimiento;
        alumno.Matricula = matricula;
        alumno.GrupoId = req.GrupoId;
    }

    private static string? Limpiar(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static IQueryable<AlumnoResponse> Proyectar(IQueryable<Alumno> q) =>
        q.Select(a => new AlumnoResponse(
            a.Id, a.Nombres, a.ApellidoPaterno, a.ApellidoMaterno, a.FechaNacimiento,
            a.Matricula, a.Activo,
            DateTime.SpecifyKind(a.FechaAlta, DateTimeKind.Utc),
            a.Pulseras.Where(p => p.Activa && !p.DelDia)   // su pulsera fija (la del día se ve en «Pulseras del día»)
                .Select(p => new PulseraResumen(p.Id, p.IdentificadorBle))
                .FirstOrDefault(),
            a.Grupo == null ? null : new GrupoResumen(a.Grupo.Id, a.Grupo.Nombre)));
}
