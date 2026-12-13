using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using SafeBand.api.Data;
using SafeBand.api.Models;
using SafeBand.api.Servicios;

namespace SafeBand.api.Endpoints;


public static class DatosEscuelaEndpoints
{
    private const string FormatoHora = @"^([01]?[0-9]|2[0-3]):[0-5][0-9]$";
    private const string ErrorHora = "Escribe la hora como HH:mm (por ejemplo 07:30 o 15:00).";

    // Las horas son "HH:mm" (hora local de la escuela). Si no se mandan, se queda la que estaba.
    public record DatosEscuelaDto(
        [property: Required(ErrorMessage = "El campo 'nombre' es obligatorio.")]
        [property: StringLength(150, ErrorMessage = "El campo 'nombre' admite máximo 150 caracteres.")]
        string? Nombre,

        [property: RegularExpression(@"^[0-9 +()\-]{7,20}$", ErrorMessage = "El teléfono solo admite números, espacios, +, ( ) y guiones (7 a 20 caracteres).")]
        string? Telefono = null,

        [property: RegularExpression(FormatoHora, ErrorMessage = ErrorHora)] string? Entrada = null,
        [property: RegularExpression(FormatoHora, ErrorMessage = ErrorHora)] string? Salida = null,
        [property: RegularExpression(FormatoHora, ErrorMessage = ErrorHora)] string? Abre = null,
        [property: RegularExpression(FormatoHora, ErrorMessage = ErrorHora)] string? Cierra = null);

    public static void MapDatosEscuela(this WebApplication app)
    {
        var datos = app.MapGroup("/api/datos-escuela").WithTags("Escuela");
        datos.MapGet("/", Obtener).RequireAuthorization().WithSummary("Nombre, teléfono y horario de la escuela");
        datos.MapPut("/", Guardar).RequireAuthorization(Politicas.SoloAdministrador).WithSummary("Cambia el nombre, el teléfono y el horario de la escuela");
    }


    private static async Task<IResult> Obtener(AppDbContext db, IConfiguration config)
    {
        var d = await db.DatosEscuela.AsNoTracking().FirstOrDefaultAsync(x => x.Id == 1);
        var h = await Horarios.DeLaEscuela(db, config);
        return Results.Ok(new DatosEscuelaDto(d?.Nombre ?? "", d?.Telefono,
            Horarios.Texto(h.Entrada), Horarios.Texto(h.Salida), Horarios.Texto(h.Abre), Horarios.Texto(h.Cierra)));
    }


    private static async Task<IResult> Guardar(DatosEscuelaDto req, AppDbContext db, IConfiguration config)
    {
        var actual = await Horarios.DeLaEscuela(db, config);
        var entrada = Horarios.Leer(req.Entrada) ?? actual.Entrada;
        var salida = Horarios.Leer(req.Salida) ?? actual.Salida;
        var abre = Horarios.Leer(req.Abre) ?? actual.Abre;
        var cierra = Horarios.Leer(req.Cierra) ?? actual.Cierra;
        var nuevo = new HorarioEscuela(entrada, salida, abre, cierra);
        if (Horarios.Validar(entrada, salida, nuevo, "Horario normal") is { } error)
            return Results.BadRequest(new { error });

        // Los horarios que ya capturaron los padres deben seguir dentro de las horas en que la escuela está abierta
        var fuera = await db.HorariosAlumno.AsNoTracking()
            .Where(x => x.Alumno.Activo && ((x.Entrada != null && x.Entrada < abre) || (x.Salida != null && x.Salida > cierra)))
            .Select(x => x.Alumno.Nombres + " " + x.Alumno.ApellidoPaterno)
            .Distinct().Take(5).ToListAsync();
        if (fuera.Count > 0)
            return Results.Conflict(new { error = $"Hay horarios de alumnos fuera de ese rango ({string.Join(", ", fuera)}). Corrígelos primero o amplía las horas." });

        var d = await db.DatosEscuela.FirstOrDefaultAsync(x => x.Id == 1);
        if (d is null) db.DatosEscuela.Add(d = new DatosEscuela { Id = 1 });
        d.Nombre = req.Nombre!.Trim();
        d.Telefono = string.IsNullOrWhiteSpace(req.Telefono) ? null : req.Telefono.Trim();
        (d.Entrada, d.Salida, d.Abre, d.Cierra) = (entrada, salida, abre, cierra);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }
}
