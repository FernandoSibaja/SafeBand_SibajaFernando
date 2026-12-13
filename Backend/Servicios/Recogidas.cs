using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SafeBand.api.Data;
using SafeBand.api.Models;

namespace SafeBand.api.Servicios;

public static class Recogidas
{
    public const int MaxFallosPin = 5;
    public static readonly TimeSpan Bloqueo = TimeSpan.FromMinutes(15);

    private static readonly PasswordHasher<PersonaAutorizada> Hasher = new();

    /// <summary>PIN nuevo de 4 dígitos; se guarda solo su hash.</summary>
    public static string NuevoPin(PersonaAutorizada p)
    {
        var pin = RandomNumberGenerator.GetInt32(0, 10000).ToString("D4");
        p.PinHash = Hasher.HashPassword(p, pin);
        p.FallosPin = 0;
        p.BloqueadaHasta = null;
        return pin;
    }

    public static bool PinCorrecto(PersonaAutorizada p, string pin) =>
        Hasher.VerifyHashedPassword(p, p.PinHash, pin) != PasswordVerificationResult.Failed;

    /// <summary>El día de hoy en la escuela, en UTC: [inicio, fin).</summary>
    public static (DateTime Inicio, DateTime Fin) Hoy(IConfiguration config, DateTime? ahoraUtc = null)
    {
        var local = HoraEscuela.Local(ahoraUtc ?? DateTime.UtcNow, config);
        var inicio = HoraEscuela.Utc(local.Date, config);
        return (inicio, HoraEscuela.Utc(local.Date.AddDays(1), config));
    }

    public static DateOnly FechaLocal(IConfiguration config) =>
        DateOnly.FromDateTime(HoraEscuela.Local(DateTime.UtcNow, config));

    public record Resultado(int Estado, string? Error, int? RecogidaId);

    /// <summary>
    /// Las reglas de la entrega, iguales en la página y en la terminal: ya entregado hoy → 409; no autorizada o
    /// vencida → 400; PIN bloqueado → 423; PIN equivocado → 400 (al 5.º se bloquea 15 min); si todo está bien → 201,
    /// se cierran sus alertas de sin señal / salida sin recogida y se libera su pulsera del día. Cada intento queda registrado.
    /// Quien registra: usuarioId (página) o terminal (terminal física).
    /// </summary>
    public static async Task<Resultado> Entregar(AppDbContext db, IConfiguration config, Alumno alumno, PersonaAutorizada persona,
        string pin, string? usuarioId, string? terminal)
    {
        var ahora = DateTime.UtcNow;
        var (inicio, fin) = Hoy(config, ahora);
        var nombreAlumno = $"{alumno.Nombres} {alumno.ApellidoPaterno}";

        var ya = await db.Recogidas.AsNoTracking()
            .Where(r => r.AlumnoId == alumno.Id && r.Resultado == ResultadoRecogida.Entregado && r.Hora >= inicio && r.Hora < fin)
            .Select(r => new { r.Hora, Persona = r.Persona != null ? r.Persona.Nombre : null })
            .FirstOrDefaultAsync();
        if (ya is not null)
            return new(409, $"{nombreAlumno} ya se entregó hoy a las {HoraLocal(ya.Hora, config)} a {ya.Persona}.", null);

        async Task<int> Registrar(ResultadoRecogida resultado)
        {
            var r = new Recogida
            {
                AlumnoId = alumno.Id, PersonaId = persona.Id, Hora = ahora, Resultado = resultado,
                RegistradaPorId = usuarioId, Terminal = terminal,
            };
            db.Recogidas.Add(r);
            await db.SaveChangesAsync();
            return r.Id;
        }

        var autorizada = persona.Activa && persona.Alumnos.Any(a => a.AlumnoId == alumno.Id)
            && (persona.VigenteHasta is null || persona.VigenteHasta >= FechaLocal(config));
        if (!autorizada)
        {
            await Registrar(ResultadoRecogida.NoAutorizada);
            return new(400, $"{persona.Nombre} no está autorizada para recoger a {nombreAlumno}. No lo entregues.", null);
        }

        if (persona.BloqueadaHasta > ahora)
        {
            await Registrar(ResultadoRecogida.Bloqueada);
            var minutos = (int)Math.Ceiling((persona.BloqueadaHasta.Value - ahora).TotalMinutes);
            return new(423, $"El PIN de {persona.Nombre} está bloqueado por intentos fallidos. Espera {minutos} min o pide a la dirección un PIN nuevo.", null);
        }

        if (!PinCorrecto(persona, pin))
        {
            persona.FallosPin++;
            var quedan = MaxFallosPin - persona.FallosPin;
            if (quedan <= 0)
            {
                persona.FallosPin = 0;
                persona.BloqueadaHasta = ahora + Bloqueo;
            }
            await Registrar(ResultadoRecogida.PinIncorrecto);
            return new(400, quedan <= 0
                ? $"PIN incorrecto. El PIN de {persona.Nombre} quedó bloqueado {Bloqueo.TotalMinutes:0} min."
                : quedan == 1 ? "PIN incorrecto. Queda 1 intento." : $"PIN incorrecto. Quedan {quedan} intentos.", null);
        }

        persona.FallosPin = 0;
        // Ya salió con quien debía: se cierran las alertas de que dejó de detectarse
        var abiertas = await db.Alertas
            .Where(a => a.AlumnoId == alumno.Id && a.Fin == null
                && (a.Tipo == TipoAlerta.SinSenal || a.Tipo == TipoAlerta.SalidaSinRecogida))
            .ToListAsync();
        foreach (var a in abiertas)
        {
            a.Fin = ahora;
            a.DesactivadaDesde = OrigenDesactivacion.Pagina;
            a.DesactivadaPorId = usuarioId;
        }
        // Su pulsera del día regresa a la caja
        await PulserasDelDia.LiberarDeAlumno(db, alumno.Id, MotivoLiberacion.Recogida, usuarioId, ahora);
        return new(201, null, await Registrar(ResultadoRecogida.Entregado));
    }

    public static string HoraLocal(DateTime utc, IConfiguration config) =>
        HoraEscuela.Local(utc, config).ToString("h:mm tt", new System.Globalization.CultureInfo("es-MX"));

    /// <summary>Alumnos que ya fueron entregados hoy.</summary>
    public static async Task<HashSet<int>> RecogidosHoy(AppDbContext db, IConfiguration config, DateTime ahoraUtc)
    {
        var (inicio, fin) = Hoy(config, ahoraUtc);
        return (await db.Recogidas.AsNoTracking()
                .Where(r => r.Resultado == ResultadoRecogida.Entregado && r.Hora >= inicio && r.Hora < fin)
                .Select(r => r.AlumnoId)
                .Distinct()
                .ToListAsync())
            .ToHashSet();
    }
}
