using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SafeBand.api.Contracts;
using SafeBand.api.Data;
using SafeBand.api.Models;
using SafeBand.api.Servicios;

namespace SafeBand.api.Endpoints;

// Pulseras del día (cualquier personal): en la mañana se toma cualquier pulsera libre de la caja y se le
// asigna a un niño; al entregarlo se libera sola. Las pulseras fijas no se tocan aquí.
public static class PulserasDelDiaEndpoints
{
    public static void MapPulserasDelDia(this WebApplication app)
    {
        var g = app.MapGroup("/api/pulseras-del-dia").WithTags("Pulseras")
            .RequireAuthorization(Politicas.Personal);

        g.MapGet("/", Listar).WithSummary("Pulseras del día (libres y asignadas) y alumnos que todavía no traen pulsera hoy");
        g.MapGet("/por-uid/{uid}", PorUid).WithSummary("¿De qué pulsera del día es este sticker? (para «Leer de la terminal»)");
        g.MapPost("/asignar", Asignar).WithSummary("Da una pulsera del día a un alumno (por Id o por el UID de su sticker)");
        g.MapPost("/{id:int}/liberar", Liberar).WithSummary("Le quita la pulsera del día al niño que la trae (regresa a la caja)");
    }

    // GET /api/pulseras-del-dia
    private static async Task<IResult> Listar(AppDbContext db, IConfiguration config)
    {
        var pulseras = await db.Pulseras.AsNoTracking()
            .Where(p => p.DelDia && p.Activa)
            .OrderBy(p => p.IdentificadorBle)
            .Select(p => new PulseraDelDiaResponse(
                p.Id, p.IdentificadorBle, p.UidNfc != null, p.AlumnoId,
                p.Alumno != null ? p.Alumno.Nombres + " " + p.Alumno.ApellidoPaterno : null,
                p.Alumno != null && p.Alumno.Grupo != null ? p.Alumno.Grupo.Nombre : null,
                p.AsignadaDesde == null ? null : DateTime.SpecifyKind(p.AsignadaDesde.Value, DateTimeKind.Utc),
                p.UltimaLectura == null ? null : DateTime.SpecifyKind(p.UltimaLectura.Value, DateTimeKind.Utc)))
            .ToListAsync();

        // Los que ya se entregaron hoy no necesitan pulsera
        var recogidos = await Recogidas.RecogidosHoy(db, config, DateTime.UtcNow);
        var sinPulsera = (await db.Alumnos.AsNoTracking()
                .Where(a => a.Activo && !a.Pulseras.Any(p => p.Activa))
                .OrderBy(a => a.Grupo != null ? a.Grupo.Nombre : "~").ThenBy(a => a.Nombres).ThenBy(a => a.ApellidoPaterno)
                .Select(a => new AlumnoSinPulsera(a.Id, a.Nombres + " " + a.ApellidoPaterno, a.Grupo != null ? a.Grupo.Nombre : null, a.Matricula))
                .ToListAsync())
            .Where(a => !recogidos.Contains(a.Id))
            .ToList();

        return Results.Ok(new PulserasDelDiaResponse(pulseras, sinPulsera));
    }

    // GET /api/pulseras-del-dia/por-uid/04A1B2C3
    private static async Task<IResult> PorUid(string uid, AppDbContext db)
    {
        var (limpio, error) = Nfc.Normalizar(uid, "uid");
        if (error is not null) return Results.BadRequest(new { error });
        var pulsera = await db.Pulseras.AsNoTracking().Where(p => p.UidNfc == limpio && p.DelDia && p.Activa)
            .Select(p => new { p.Id, p.IdentificadorBle }).FirstOrDefaultAsync();
        return pulsera is null ? Results.NotFound(new { error = "Esa etiqueta no es una pulsera del día." }) : Results.Ok(pulsera);
    }

    // POST /api/pulseras-del-dia/asignar { pulseraId | uid, alumnoId }
    private static async Task<IResult> Asignar(AsignarDelDiaRequest req, ClaimsPrincipal yo, UserManager<Usuario> usuarios, AppDbContext db)
    {
        Pulsera? pulsera;
        if (req.PulseraId is int id)
        {
            pulsera = await db.Pulseras.FindAsync(id);
        }
        else
        {
            var (uid, error) = Nfc.Normalizar(req.Uid, "uid");
            if (error is not null) return Results.BadRequest(new { error });
            if (uid is null) return Results.BadRequest(new { error = "Indica la pulsera (pulseraId o uid)." });
            pulsera = await db.Pulseras.FirstOrDefaultAsync(p => p.UidNfc == uid);
        }
        if (pulsera is null) return Results.NotFound(new { error = "Esa pulsera no está registrada." });

        var alumno = await db.Alumnos.FindAsync(req.AlumnoId!.Value);
        if (alumno is null) return Results.NotFound(new { error = $"No existe el alumno {req.AlumnoId}." });

        var ahora = DateTime.UtcNow;
        if (await PulserasDelDia.Asignar(db, pulsera, alumno, usuarios.GetUserId(yo), ahora) is { } fallo)
            return Results.Json(new { error = fallo.Error }, statusCode: fallo.Estado);
        await db.SaveChangesAsync();
        return Results.Ok(new { pulsera.Id, pulsera.IdentificadorBle, Alumno = $"{alumno.Nombres} {alumno.ApellidoPaterno}" });
    }

    // POST /api/pulseras-del-dia/{id}/liberar
    private static async Task<IResult> Liberar(int id, ClaimsPrincipal yo, UserManager<Usuario> usuarios, AppDbContext db)
    {
        var pulsera = await db.Pulseras.FindAsync(id);
        if (pulsera is null) return Results.NotFound(new { error = $"No existe la pulsera {id}." });
        if (!pulsera.DelDia) return Results.BadRequest(new { error = $"La pulsera {pulsera.IdentificadorBle} es fija; se cambia en «Pulseras»." });
        if (pulsera.AlumnoId is null) return Results.Conflict(new { error = $"La pulsera {pulsera.IdentificadorBle} ya está libre." });

        await PulserasDelDia.Liberar(db, pulsera, MotivoLiberacion.Manual, usuarios.GetUserId(yo), DateTime.UtcNow);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }
}
