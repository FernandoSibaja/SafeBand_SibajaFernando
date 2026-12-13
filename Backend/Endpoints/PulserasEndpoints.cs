using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SafeBand.api.Contracts;
using SafeBand.api.Data;
using SafeBand.api.Models;

namespace SafeBand.api.Endpoints;


public static class PulserasEndpoints
{
    public static void MapPulseras(this WebApplication app)
    {
        var grupo = app.MapGroup("/api/pulseras").WithTags("Pulseras")
            .RequireAuthorization(Politicas.SoloAdministrador);

        grupo.MapGet("/", Listar).WithSummary("Lista de pulseras (?sinAsignar=true solo las libres; ?incluirInactivas=true)");
        grupo.MapGet("/{id:int}", Obtener).WithSummary("Una pulsera por su Id");
        grupo.MapPost("/", Crear).WithSummary("Da de alta una pulsera (opcionalmente ya asignada a un alumno)");
        grupo.MapPut("/{id:int}", Editar).WithSummary("Edita identificador BLE, UID NFC y alumno (alumnoId null = libre)");
        grupo.MapPut("/{id:int}/alumno", Asignar).WithSummary("Asigna la pulsera a un alumno (alumnoId = null para quitarla)");
        grupo.MapDelete("/{id:int}", DarDeBaja).WithSummary("Da de baja la pulsera (perdida o dañada): queda libre; no se borra");
        grupo.MapPost("/{id:int}/reactivar", Reactivar).WithSummary("Vuelve a activar una pulsera dada de baja (queda libre)");
    }

    // GET /api/pulseras
    private static async Task<IResult> Listar(AppDbContext db, bool? sinAsignar, bool? incluirInactivas)
    {
        var q = db.Pulseras.AsNoTracking();
        if (incluirInactivas != true) q = q.Where(p => p.Activa);
        if (sinAsignar == true) q = q.Where(p => p.AlumnoId == null);

        return Results.Ok(await Proyectar(q.OrderBy(p => p.IdentificadorBle)).ToListAsync());
    }


    private static async Task<IResult> Obtener(int id, AppDbContext db)
    {
        var pulsera = await Proyectar(db.Pulseras.AsNoTracking().Where(p => p.Id == id)).FirstOrDefaultAsync();
        return pulsera is null
            ? Results.NotFound(new { error = $"No existe la pulsera {id}." })
            : Results.Ok(pulsera);
    }


    private static async Task<IResult> Crear(GuardarPulseraRequest req, AppDbContext db)
    {
        var idBle = req.IdentificadorBle!.Trim().ToUpperInvariant();
        var (uid, errorUid) = NormalizarUid(req.UidNfc);
        if (errorUid is not null) return Results.BadRequest(new { error = errorUid });

        var conflicto = await BuscarDuplicado(db, idBle, uid, idActual: null);
        if (conflicto is not null) return Results.Conflict(new { error = conflicto });

        var errorAlumno = await ValidarAlumno(db, req.AlumnoId, pulseraId: null);
        if (errorAlumno is not null) return errorAlumno;

        // Una pulsera del día se da de alta libre: se asigna cada mañana en «Pulseras del día»
        if (req.DelDia && req.AlumnoId is not null)
            return Results.BadRequest(new { error = "Una pulsera del día se da de alta sin alumno; se asigna cada mañana en «Pulseras del día»." });

        var pulsera = new Pulsera { IdentificadorBle = idBle, UidNfc = uid, AlumnoId = req.AlumnoId, DelDia = req.DelDia, FechaAlta = DateTime.UtcNow };
        db.Pulseras.Add(pulsera);
        await db.SaveChangesAsync();  

        var respuesta = await Proyectar(db.Pulseras.Where(p => p.Id == pulsera.Id)).FirstAsync();
        return Results.Created($"/api/pulseras/{pulsera.Id}", respuesta);
    }

  
    private static async Task<IResult> Editar(int id, GuardarPulseraRequest req, AppDbContext db)
    {
        var pulsera = await db.Pulseras.FindAsync(id);
        if (pulsera is null) return Results.NotFound(new { error = $"No existe la pulsera {id}." });

        var idBle = req.IdentificadorBle!.Trim().ToUpperInvariant();
        var (uid, errorUid) = NormalizarUid(req.UidNfc);
        if (errorUid is not null) return Results.BadRequest(new { error = errorUid });

        var conflicto = await BuscarDuplicado(db, idBle, uid, idActual: id);
        if (conflicto is not null) return Results.Conflict(new { error = conflicto });

        if (!pulsera.Activa && req.AlumnoId is not null)
            return Results.BadRequest(new { error = $"La pulsera {pulsera.IdentificadorBle} está dada de baja; reactívala para asignarla." });

        pulsera.IdentificadorBle = idBle;
        pulsera.UidNfc = uid;

        if (req.DelDia)
        {
            // Del día: el alumno no se cambia aquí (se asigna y libera en «Pulseras del día»); si era fija, queda libre
            if (!pulsera.DelDia) { pulsera.AlumnoId = null; pulsera.AsignadaDesde = null; }
            pulsera.DelDia = true;
        }
        else
        {
            var errorAlumno = await ValidarAlumno(db, req.AlumnoId, pulseraId: id);
            if (errorAlumno is not null) return errorAlumno;
            if (pulsera.DelDia) await Servicios.PulserasDelDia.Liberar(db, pulsera, MotivoLiberacion.Manual, null, DateTime.UtcNow);
            pulsera.DelDia = false;
            pulsera.AlumnoId = req.AlumnoId;
        }
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> Reactivar(int id, AppDbContext db)
    {
        var pulsera = await db.Pulseras.FindAsync(id);
        if (pulsera is null) return Results.NotFound(new { error = $"No existe la pulsera {id}." });

        pulsera.Activa = true;
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult?> ValidarAlumno(AppDbContext db, int? alumnoId, int? pulseraId)
    {
        if (alumnoId is null) return null;

        var alumno = await db.Alumnos.FindAsync(alumnoId.Value);
        if (alumno is null || !alumno.Activo)
            return Results.BadRequest(new { error = $"El alumno {alumnoId} no existe o está dado de baja." });

        var otra = await db.Pulseras.FirstOrDefaultAsync(p => p.AlumnoId == alumno.Id && p.Activa && p.Id != pulseraId);
        if (otra is not null)
            return Results.Conflict(new
            {
                error = $"{alumno.Nombres} {alumno.ApellidoPaterno} ya tiene la pulsera {otra.IdentificadorBle}. Quítasela o dala de baja primero."
            });
        return null;
    }


    private static async Task<IResult> Asignar(int id, AsignarPulseraRequest req, AppDbContext db)
    {
        var pulsera = await db.Pulseras.Include(p => p.Alumno).FirstOrDefaultAsync(p => p.Id == id);
        if (pulsera is null) return Results.NotFound(new { error = $"No existe la pulsera {id}." });
        if (pulsera.DelDia)
            return Results.BadRequest(new { error = $"La pulsera {pulsera.IdentificadorBle} es del día: se asigna en «Pulseras del día»." });


        if (req.AlumnoId is null)
        {
            pulsera.AlumnoId = null;
            await db.SaveChangesAsync();
            return Results.NoContent();
        }

        if (!pulsera.Activa)
            return Results.BadRequest(new { error = $"La pulsera {pulsera.IdentificadorBle} está dada de baja." });

        var alumno = await db.Alumnos.FindAsync(req.AlumnoId.Value);
        if (alumno is null || !alumno.Activo)
            return Results.BadRequest(new { error = $"El alumno {req.AlumnoId} no existe o está dado de baja." });

        if (pulsera.AlumnoId == alumno.Id) return Results.NoContent();  


        if (pulsera.AlumnoId is not null)
            return Results.Conflict(new
            {
                error = $"La pulsera {pulsera.IdentificadorBle} ya está asignada a {pulsera.Alumno!.Nombres} {pulsera.Alumno.ApellidoPaterno}. Quítale la asignación primero."
            });


        var otra = await db.Pulseras.FirstOrDefaultAsync(p => p.AlumnoId == alumno.Id && p.Activa && p.Id != id);
        if (otra is not null)
            return Results.Conflict(new
            {
                error = $"{alumno.Nombres} {alumno.ApellidoPaterno} ya tiene la pulsera {otra.IdentificadorBle} activa. Dala de baja o quítale la asignación primero."
            });

        pulsera.AlumnoId = alumno.Id;
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> DarDeBaja(int id, AppDbContext db)
    {
        var pulsera = await db.Pulseras.FindAsync(id);
        if (pulsera is null) return Results.NotFound(new { error = $"No existe la pulsera {id}." });

        await Servicios.PulserasDelDia.Liberar(db, pulsera, MotivoLiberacion.Manual, null, DateTime.UtcNow);
        pulsera.Activa = false;
        pulsera.AlumnoId = null;
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static (string? uid, string? error) NormalizarUid(string? texto) => Servicios.Nfc.Normalizar(texto);

    private static async Task<string?> BuscarDuplicado(AppDbContext db, string idBle, string? uid, int? idActual)
    {
        if (await db.Pulseras.AnyAsync(p => p.IdentificadorBle == idBle && p.Id != idActual))
            return $"Ya existe una pulsera con el identificador {idBle}.";
        if (uid is not null && await db.Pulseras.AnyAsync(p => p.UidNfc == uid && p.Id != idActual))
            return $"Ya existe una pulsera con el UID NFC {uid}.";
        if (uid is not null && await db.PersonasAutorizadas.AnyAsync(p => p.UidNfc == uid))
            return $"El UID NFC {uid} es la tarjeta de una persona autorizada.";
        return null;
    }

    private static IQueryable<PulseraResponse> Proyectar(IQueryable<Pulsera> q) =>
        q.Select(p => new PulseraResponse(
            p.Id, p.IdentificadorBle, p.UidNfc, p.Activa,
            DateTime.SpecifyKind(p.FechaAlta, DateTimeKind.Utc),
            p.UltimaLectura == null ? null : DateTime.SpecifyKind(p.UltimaLectura.Value, DateTimeKind.Utc),
            p.AlumnoId,
            p.Alumno == null ? null : p.Alumno.Nombres + " " + p.Alumno.ApellidoPaterno,
            p.DelDia));
}
