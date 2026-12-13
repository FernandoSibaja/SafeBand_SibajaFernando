using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SafeBand.api.Contracts;
using SafeBand.api.Data;
using SafeBand.api.Models;
using SafeBand.api.Servicios;

namespace SafeBand.api.Endpoints;

// Horario de cada alumno (lunes a viernes). Lo captura el padre en «Mis hijos» y aplica de inmediato;
// el personal lo ve y lo puede corregir: el administrador de cualquier alumno, el maestro de los de sus grupos.
public static class HorariosEndpoints
{
    public static void MapHorarios(this WebApplication app)
    {
        var g = app.MapGroup("/api/alumnos/{id:int}/horario").WithTags("Alumnos").RequireAuthorization();
        g.MapGet("/", Obtener).WithSummary("Horario de lunes a viernes del alumno (los días sin horas usan el normal de la escuela)");
        g.MapPut("/", Guardar).WithSummary("Guarda el horario de la semana del alumno (padre del alumno, su maestro o el administrador)");
    }

    // GET /api/alumnos/{id}/horario
    private static async Task<IResult> Obtener(int id, ClaimsPrincipal yo, UserManager<Usuario> usuarios, AppDbContext db, IConfiguration config)
    {
        var (alumno, rechazo) = await Buscar(id, yo, usuarios, db);
        if (rechazo is not null) return rechazo;
        return Results.Ok(await Respuesta(alumno!, db, config));
    }

    // PUT /api/alumnos/{id}/horario { dias: [{ dia: 2, entrada: "06:30", salida: "17:30" }, …] }
    private static async Task<IResult> Guardar(int id, GuardarHorarioRequest req, ClaimsPrincipal yo, UserManager<Usuario> usuarios,
        AppDbContext db, IConfiguration config)
    {
        var (alumno, rechazo) = await Buscar(id, yo, usuarios, db);
        if (rechazo is not null) return rechazo;

        var escuela = await Horarios.DeLaEscuela(db, config);
        var pedidos = new Dictionary<DayOfWeek, (TimeOnly? Entrada, TimeOnly? Salida)>();
        foreach (var d in req.Dias ?? [])
        {
            if (d.Dia is < 1 or > 5) return Results.BadRequest(new { error = "Solo se capturan de lunes (1) a viernes (5)." });
            var dia = (DayOfWeek)d.Dia;
            var nombre = Horarios.NombreDia(dia);
            if (pedidos.ContainsKey(dia)) return Results.BadRequest(new { error = $"{nombre} viene dos veces." });

            var entrada = Horarios.Leer(d.Entrada);
            var salida = Horarios.Leer(d.Salida);
            if (!string.IsNullOrWhiteSpace(d.Entrada) && entrada is null || !string.IsNullOrWhiteSpace(d.Salida) && salida is null)
                return Results.BadRequest(new { error = $"{nombre}: escribe la hora como HH:mm (por ejemplo 07:30)." });
            // Igual a la normal = no es especial
            if (entrada == escuela.Entrada) entrada = null;
            if (salida == escuela.Salida) salida = null;
            if (entrada is null && salida is null) continue;

            if (Horarios.Validar(entrada ?? escuela.Entrada, salida ?? escuela.Salida, escuela, nombre) is { } error)
                return Results.BadRequest(new { error });
            pedidos[dia] = (entrada, salida);
        }

        // Solo se tocan los días que cambiaron, para que «quién lo cambió» sea cierto
        var miId = usuarios.GetUserId(yo);
        var ahora = DateTime.UtcNow;
        var actuales = await db.HorariosAlumno.Where(h => h.AlumnoId == id).ToListAsync();
        foreach (var h in actuales.Where(h => !pedidos.ContainsKey(h.Dia)))
            db.HorariosAlumno.Remove(h);
        foreach (var (dia, (entrada, salida)) in pedidos)
        {
            var h = actuales.FirstOrDefault(x => x.Dia == dia);
            if (h is null) db.HorariosAlumno.Add(h = new HorarioAlumno { AlumnoId = id, Dia = dia });
            else if (h.Entrada == entrada && h.Salida == salida) continue;
            (h.Entrada, h.Salida, h.CambiadoPorId, h.CambiadoEn) = (entrada, salida, miId, ahora);
        }
        await db.SaveChangesAsync();
        return Results.Ok(await Respuesta(alumno!, db, config));
    }

    /// <summary>El alumno, si la cuenta puede ver y cambiar su horario.</summary>
    private static async Task<(Alumno?, IResult?)> Buscar(int id, ClaimsPrincipal yo, UserManager<Usuario> usuarios, AppDbContext db)
    {
        var alumno = await db.Alumnos.AsNoTracking().Include(a => a.Grupo).FirstOrDefaultAsync(a => a.Id == id);
        var noExiste = Results.NotFound(new { error = $"No existe el alumno {id}." });
        if (alumno is null) return (null, noExiste);
        if (yo.IsInRole(Roles.Administrador)) return (alumno, null);

        var u = await usuarios.GetUserAsync(yo);
        if (u is null) return (null, Results.Unauthorized());
        var puede = yo.IsInRole(Roles.Maestro)
            ? alumno.Grupo is { Activo: true } && alumno.Grupo.MaestroId == u.Id
            : u.TutorId is not null && await db.TutoresAlumnos.AnyAsync(t => t.TutorId == u.TutorId && t.AlumnoId == id);
        // A quien no le toca se le contesta igual que si no existiera
        return puede && alumno.Activo ? (alumno, null) : (null, noExiste);
    }

    private static async Task<HorarioAlumnoResponse> Respuesta(Alumno a, AppDbContext db, IConfiguration config)
    {
        var escuela = await Horarios.DeLaEscuela(db, config);
        var suyos = await db.HorariosAlumno.AsNoTracking().Where(h => h.AlumnoId == a.Id)
            .Select(h => new { h.Dia, h.Entrada, h.Salida, h.CambiadoEn,
                Quien = h.CambiadoPor != null ? (h.CambiadoPor.NombreMostrar != "" ? h.CambiadoPor.NombreMostrar : h.CambiadoPor.Email) : null })
            .ToListAsync();
        var dias = Horarios.DiasDeClases.Select(d =>
        {
            var h = suyos.FirstOrDefault(x => x.Dia == d);
            return new DiaHorarioResponse((int)d, Horarios.NombreDia(d),
                h?.Entrada is { } e ? Horarios.Texto(e) : null,
                h?.Salida is { } s ? Horarios.Texto(s) : null,
                h?.Quien,
                h is null ? null : DateTime.SpecifyKind(h.CambiadoEn, DateTimeKind.Utc));
        }).ToList();
        return new HorarioAlumnoResponse(a.Id, $"{a.Nombres} {a.ApellidoPaterno}",
            new HorarioEscuelaDto(Horarios.Texto(escuela.Entrada), Horarios.Texto(escuela.Salida), Horarios.Texto(escuela.Abre), Horarios.Texto(escuela.Cierra)),
            dias);
    }
}
