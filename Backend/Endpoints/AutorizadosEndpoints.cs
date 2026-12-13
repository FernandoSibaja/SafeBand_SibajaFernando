using Microsoft.EntityFrameworkCore;
using SafeBand.api.Contracts;
using SafeBand.api.Data;
using SafeBand.api.Models;
using SafeBand.api.Servicios;

namespace SafeBand.api.Endpoints;

// Personas autorizadas para recoger alumnos. Solo el Administrador las da de alta.
public static class AutorizadosEndpoints
{
    public static void MapAutorizados(this WebApplication app)
    {
        var g = app.MapGroup("/api/autorizados").WithTags("Recogida")
            .RequireAuthorization(Politicas.SoloAdministrador);

        g.MapGet("/", Listar).WithSummary("Personas autorizadas para recoger, con sus alumnos (?incluirInactivos=true)");
        g.MapPost("/", Crear).WithSummary("Da de alta a una persona autorizada; responde su PIN (solo esta vez)");
        g.MapPut("/{id:int}", Editar).WithSummary("Edita sus datos y a qué alumnos puede recoger (el PIN no cambia)");
        g.MapPost("/{id:int}/pin", NuevoPin).WithSummary("Genera un PIN nuevo (el anterior deja de servir y se desbloquea)");
        g.MapDelete("/{id:int}", DarDeBaja).WithSummary("Da de baja a la persona: ya no puede recoger (no se borra)");
        g.MapPost("/{id:int}/reactivar", Reactivar).WithSummary("Vuelve a activar a una persona dada de baja");
    }

    // GET /api/autorizados
    private static async Task<IResult> Listar(AppDbContext db, IConfiguration config, bool? incluirInactivos)
    {
        var q = db.PersonasAutorizadas.AsNoTracking();
        if (incluirInactivos != true) q = q.Where(p => p.Activa);
        var lista = await Cargar(q).OrderBy(p => p.Nombre).ToListAsync();
        return Results.Ok(lista.Select(p => Respuesta(p, config)));
    }

    // POST /api/autorizados
    private static async Task<IResult> Crear(GuardarAutorizadoRequest req, AppDbContext db, IConfiguration config)
    {
        var persona = new PersonaAutorizada { FechaAlta = DateTime.UtcNow };
        var error = await Aplicar(db, persona, req);
        if (error is not null) return error;

        var pin = Recogidas.NuevoPin(persona);
        db.PersonasAutorizadas.Add(persona);
        await db.SaveChangesAsync();

        var completa = await Cargar(db.PersonasAutorizadas.Where(p => p.Id == persona.Id)).FirstAsync();
        return Results.Created($"/api/autorizados/{persona.Id}", new AutorizadoConPinResponse(Respuesta(completa, config), pin));
    }

    // PUT /api/autorizados/5
    private static async Task<IResult> Editar(int id, GuardarAutorizadoRequest req, AppDbContext db, IConfiguration config)
    {
        var persona = await db.PersonasAutorizadas.Include(p => p.Alumnos).FirstOrDefaultAsync(p => p.Id == id);
        if (persona is null) return Results.NotFound(new { error = $"No existe la persona autorizada {id}." });

        var error = await Aplicar(db, persona, req);
        if (error is not null) return error;
        await db.SaveChangesAsync();

        var completa = await Cargar(db.PersonasAutorizadas.Where(p => p.Id == id)).FirstAsync();
        return Results.Ok(Respuesta(completa, config));
    }

    // POST /api/autorizados/5/pin
    private static async Task<IResult> NuevoPin(int id, AppDbContext db, IConfiguration config)
    {
        var persona = await db.PersonasAutorizadas.FindAsync(id);
        if (persona is null) return Results.NotFound(new { error = $"No existe la persona autorizada {id}." });
        if (!persona.Activa) return Results.Conflict(new { error = "La persona está dada de baja. Reactívala primero." });

        var pin = Recogidas.NuevoPin(persona);
        await db.SaveChangesAsync();
        var completa = await Cargar(db.PersonasAutorizadas.Where(p => p.Id == id)).FirstAsync();
        return Results.Ok(new AutorizadoConPinResponse(Respuesta(completa, config), pin));
    }

    // DELETE /api/autorizados/5
    private static async Task<IResult> DarDeBaja(int id, AppDbContext db)
    {
        var persona = await db.PersonasAutorizadas.FindAsync(id);
        if (persona is null) return Results.NotFound(new { error = $"No existe la persona autorizada {id}." });
        persona.Activa = false;
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    // POST /api/autorizados/5/reactivar
    private static async Task<IResult> Reactivar(int id, AppDbContext db)
    {
        var persona = await db.PersonasAutorizadas.FindAsync(id);
        if (persona is null) return Results.NotFound(new { error = $"No existe la persona autorizada {id}." });
        persona.Activa = true;
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    /// <summary>Copia los datos y deja exactamente los alumnos de la lista. Devuelve un error o null.</summary>
    private static async Task<IResult?> Aplicar(AppDbContext db, PersonaAutorizada p, GuardarAutorizadoRequest req)
    {
        var ids = req.AlumnoIds!.Distinct().ToList();
        var existentes = await db.Alumnos.Where(a => ids.Contains(a.Id) && a.Activo).Select(a => a.Id).ToListAsync();
        var faltan = ids.Except(existentes).ToList();
        if (faltan.Count > 0)
            return Results.BadRequest(new { error = $"No existe el alumno {faltan[0]} o está dado de baja." });
        if (req.TutorId is int tutorId && !await db.Tutores.AnyAsync(t => t.Id == tutorId))
            return Results.BadRequest(new { error = $"No existe el tutor {tutorId}." });
        var (uid, errorUid) = Nfc.Normalizar(req.UidNfc);
        if (errorUid is not null) return Results.BadRequest(new { error = errorUid });
        if (uid is not null && await db.PersonasAutorizadas.AnyAsync(x => x.UidNfc == uid && x.Id != p.Id))
            return Results.Conflict(new { error = $"La tarjeta {uid} ya es de otra persona autorizada." });
        if (uid is not null && await db.Pulseras.AnyAsync(x => x.UidNfc == uid))
            return Results.Conflict(new { error = $"El UID {uid} es el sticker de una pulsera, no una tarjeta." });

        p.Nombre = req.Nombre!.Trim();
        p.Parentesco = string.IsNullOrWhiteSpace(req.Parentesco) ? null : req.Parentesco.Trim();
        p.Telefono = string.IsNullOrWhiteSpace(req.Telefono) ? null : req.Telefono.Trim();
        p.TutorId = req.TutorId;
        p.VigenteHasta = req.VigenteHasta;
        p.UidNfc = uid;

        p.Alumnos.RemoveAll(a => !ids.Contains(a.AlumnoId));
        foreach (var id in ids.Where(id => p.Alumnos.All(a => a.AlumnoId != id)))
            p.Alumnos.Add(new AutorizacionRecogida { AlumnoId = id });
        return null;
    }

    private static IQueryable<PersonaAutorizada> Cargar(IQueryable<PersonaAutorizada> q) =>
        q.Include(p => p.Alumnos).ThenInclude(a => a.Alumno);

    private static AutorizadoResponse Respuesta(PersonaAutorizada p, IConfiguration config) => new(
        p.Id, p.Nombre, p.Parentesco, p.Telefono, p.UidNfc, p.TutorId, p.VigenteHasta,
        p.VigenteHasta is { } v && v < Recogidas.FechaLocal(config),
        p.BloqueadaHasta > DateTime.UtcNow,
        p.Activa,
        p.Alumnos.Where(a => a.Alumno.Activo)
            .Select(a => new AlumnoBreve(a.AlumnoId, $"{a.Alumno.Nombres} {a.Alumno.ApellidoPaterno}"))
            .OrderBy(a => a.Nombre).ToList());
}
