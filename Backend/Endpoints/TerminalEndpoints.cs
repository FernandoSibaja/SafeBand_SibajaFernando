using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SafeBand.api.Contracts;
using SafeBand.api.Data;
using SafeBand.api.Models;
using SafeBand.api.Servicios;

namespace SafeBand.api.Endpoints;

// Terminal física de recogida (ESP32 + lector NFC + teclado). No inicia sesión: se identifica con el
// encabezado X-Clave-Terminal, que debe ser igual a Terminal:Clave (user-secrets / appsettings.Production.json).
// Flujo: tarjeta de quien recoge → PIN → pulsera del niño → POST /api/terminal/recogida.
public static class TerminalEndpoints
{
    public static void MapTerminal(this WebApplication app)
    {
        var g = app.MapGroup("/api/terminal").WithTags("Recogida");

        g.MapPost("/leida", Leida).AllowAnonymous()
            .WithSummary("La terminal avisa qué tarjeta o sticker se acercó; responde si es una persona o una pulsera (encabezado X-Clave-Terminal)");
        g.MapPost("/recogida", Recogida).AllowAnonymous()
            .WithSummary("Entrega desde la terminal: tarjeta + PIN + pulsera, con las mismas reglas que la página (encabezado X-Clave-Terminal)");
        g.MapGet("/ultima", Ultima).RequireAuthorization(Politicas.Personal)
            .WithSummary("Última tarjeta o sticker leído en una terminal en el último minuto (para asignarla desde la página)");
    }

    // POST /api/terminal/leida { terminal, uid }
    private static async Task<IResult> Leida(TerminalLeidaRequest req, HttpRequest http, AppDbContext db, IConfiguration config)
    {
        if (ValidarClave(http, config) is { } rechazo) return rechazo;
        var (uid, error) = Nfc.Normalizar(req.Uid, "uid");
        if (error is not null) return Results.BadRequest(new { error });

        Nfc.Registrar(uid!, req.Terminal!.Trim());

        var persona = await db.PersonasAutorizadas.AsNoTracking().Where(p => p.UidNfc == uid && p.Activa)
            .Select(p => new { p.Nombre, p.BloqueadaHasta }).FirstOrDefaultAsync();
        if (persona is not null)
            return Results.Ok(new TerminalLeidaResponse("Persona", persona.Nombre, persona.BloqueadaHasta > DateTime.UtcNow));

        var pulsera = await db.Pulseras.AsNoTracking().Where(p => p.UidNfc == uid && p.Activa)
            .Select(p => new { Alumno = p.Alumno != null ? p.Alumno.Nombres + " " + p.Alumno.ApellidoPaterno : null })
            .FirstOrDefaultAsync();
        // Una pulsera del día libre sale como Pulsera sin nombre (se está asignando desde la página)
        return Results.Ok(pulsera is not null
            ? new TerminalLeidaResponse("Pulsera", pulsera.Alumno, false)
            : new TerminalLeidaResponse("Desconocida", null, false));
    }

    // POST /api/terminal/recogida { terminal, tarjeta, pin, pulsera }
    private static async Task<IResult> Recogida(TerminalRecogidaRequest req, HttpRequest http, AppDbContext db,
        IConfiguration config, TelegramServicio telegram)
    {
        if (ValidarClave(http, config) is { } rechazo) return rechazo;
        var (tarjeta, e1) = Nfc.Normalizar(req.Tarjeta, "tarjeta");
        var (sticker, e2) = Nfc.Normalizar(req.Pulsera, "pulsera");
        if ((e1 ?? e2) is { } error) return Results.BadRequest(new { error });

        var persona = await db.PersonasAutorizadas.Include(p => p.Alumnos).FirstOrDefaultAsync(p => p.UidNfc == tarjeta);
        if (persona is null) return Results.NotFound(new { error = "Tarjeta no registrada." });
        var alumno = await db.Pulseras.Where(p => p.UidNfc == sticker && p.Activa && p.Alumno != null && p.Alumno.Activo)
            .Select(p => p.Alumno!).FirstOrDefaultAsync();
        if (alumno is null) return Results.NotFound(new { error = "Pulsera no registrada o sin alumno." });

        var r = await Recogidas.Entregar(db, config, alumno, persona, req.Pin!, null, req.Terminal!.Trim());
        if (r.Error is not null) return Results.Json(new { error = r.Error }, statusCode: r.Estado);

        var hecha = await RecogidasEndpoints.Proyectar(db.Recogidas.AsNoTracking().Where(x => x.Id == r.RecogidaId)).FirstAsync();
        await Avisos.Recogida(db, telegram, config, hecha, config["Escuela:Url"]);
        return Results.Created($"/api/recogidas/{hecha.Id}", new TerminalRecogidaResponse(alumno.Nombres, persona.Nombre));
    }

    // GET /api/terminal/ultima
    private static IResult Ultima() =>
        Nfc.Ultima is { } u && DateTime.UtcNow - u.Hora < TimeSpan.FromMinutes(1)
            ? Results.Ok(new { u.Uid, u.Terminal, Hora = DateTime.SpecifyKind(u.Hora, DateTimeKind.Utc) })
            : Results.NoContent();

    /// <summary>null si la clave es correcta; si no, la respuesta de rechazo.</summary>
    private static IResult? ValidarClave(HttpRequest http, IConfiguration config)
    {
        var esperada = config["Terminal:Clave"];
        if (string.IsNullOrWhiteSpace(esperada))
            return Results.Json(new { error = "La terminal no está configurada en el servidor (Terminal:Clave)." }, statusCode: 503);
        var recibida = http.Headers["X-Clave-Terminal"].ToString();
        var ok = CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(recibida), Encoding.UTF8.GetBytes(esperada));
        return ok ? null : Results.Json(new { error = "Clave de terminal incorrecta." }, statusCode: 401);
    }
}
