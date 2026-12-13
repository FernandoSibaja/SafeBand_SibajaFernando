using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SafeBand.api.Contracts;
using SafeBand.api.Data;

namespace SafeBand.api.Servicios;

/// <summary>Horario normal de la escuela y horas en que está abierta (lunes a viernes).</summary>
public record HorarioEscuela(TimeOnly Entrada, TimeOnly Salida, TimeOnly Abre, TimeOnly Cierra);

/// <summary>
/// Horario de cada niño: el normal de la escuela (Datos de la escuela, o appsettings si no se ha capturado)
/// salvo los días en que su padre (o el personal) capturó otro. De él dependen las alertas de sin señal y
/// de salida sin recogida, y a qué hora se libera sola una pulsera del día olvidada. Solo lunes a viernes.
/// </summary>
public static class Horarios
{
    public static readonly DayOfWeek[] DiasDeClases =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    public static bool EsDiaDeClases(DayOfWeek dia) => dia is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    public static async Task<HorarioEscuela> DeLaEscuela(AppDbContext db, IConfiguration config)
    {
        var d = await db.DatosEscuela.AsNoTracking().FirstOrDefaultAsync(x => x.Id == 1);
        var entrada = d?.Entrada ?? Leer(config["Escuela:Entrada"]) ?? new TimeOnly(7, 0);
        var salida = d?.Salida ?? Leer(config["Escuela:Salida"]) ?? new TimeOnly(15, 0);
        var abre = d?.Abre ?? Leer(config["Escuela:Abre"]) ?? new TimeOnly(6, 0);
        var cierra = d?.Cierra ?? Leer(config["Escuela:Cierra"]) ?? new TimeOnly(19, 0);
        // Por si alguien cambió appsettings sin cuidar el orden
        if (abre > entrada) abre = entrada;
        if (cierra < salida) cierra = salida;
        return new HorarioEscuela(entrada, salida, abre, cierra);
    }

    /// <summary>Entrada y salida de un día para los alumnos que ese día tienen horario distinto al normal.</summary>
    public static async Task<Dictionary<int, (TimeOnly Entrada, TimeOnly Salida)>> Especiales(
        AppDbContext db, HorarioEscuela escuela, DayOfWeek dia, IEnumerable<int>? alumnos = null)
    {
        if (!EsDiaDeClases(dia)) return [];
        var q = db.HorariosAlumno.AsNoTracking().Where(h => h.Dia == dia);
        if (alumnos is not null)
        {
            var ids = alumnos.Distinct().ToList();
            q = q.Where(h => ids.Contains(h.AlumnoId));
        }
        return (await q.ToListAsync())
            .ToDictionary(h => h.AlumnoId, h => (h.Entrada ?? escuela.Entrada, h.Salida ?? escuela.Salida));
    }

    /// <summary>El horario de hoy de un alumno para mostrarlo (null en fin de semana).</summary>
    public static HorarioHoy? Hoy(int alumnoId, DateTime local, HorarioEscuela escuela,
        Dictionary<int, (TimeOnly Entrada, TimeOnly Salida)> especiales)
    {
        if (!EsDiaDeClases(local.DayOfWeek)) return null;
        return especiales.TryGetValue(alumnoId, out var h)
            ? new HorarioHoy(Texto(h.Entrada), Texto(h.Salida), true)
            : new HorarioHoy(Texto(escuela.Entrada), Texto(escuela.Salida), false);
    }

    /// <summary>Revisa que un horario quede dentro de las horas en que la escuela está abierta. Devuelve el error o null.</summary>
    public static string? Validar(TimeOnly entrada, TimeOnly salida, HorarioEscuela escuela, string cual)
    {
        if (entrada < escuela.Abre)
            return $"{cual}: la escuela abre a las {Texto(escuela.Abre)}; la entrada no puede ser antes.";
        if (salida > escuela.Cierra)
            return $"{cual}: la escuela cierra a las {Texto(escuela.Cierra)}; la salida no puede ser después.";
        if (entrada >= salida)
            return $"{cual}: la entrada ({Texto(entrada)}) debe ser antes de la salida ({Texto(salida)}).";
        return null;
    }

    public static TimeOnly? Leer(string? texto) =>
        TimeOnly.TryParseExact(texto?.Trim(), ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;

    public static string Texto(TimeOnly t) => t.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string NombreDia(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => "Lunes",
        DayOfWeek.Tuesday => "Martes",
        DayOfWeek.Wednesday => "Miércoles",
        DayOfWeek.Thursday => "Jueves",
        DayOfWeek.Friday => "Viernes",
        DayOfWeek.Saturday => "Sábado",
        _ => "Domingo",
    };
}
