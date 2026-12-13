namespace SafeBand.api.Models;

/// <summary>
/// Horario distinto al normal de la escuela para un día de la semana (lunes a viernes) de un alumno.
/// Lo captura el padre (o el personal). Si Entrada o Salida es null, ese extremo usa el de la escuela.
/// Un día sin fila = horario normal.
/// </summary>
public class HorarioAlumno
{
    public int Id { get; set; }
    public int AlumnoId { get; set; }
    public Alumno Alumno { get; set; } = null!;
    public DayOfWeek Dia { get; set; }
    public TimeOnly? Entrada { get; set; }
    public TimeOnly? Salida { get; set; }

    // Quién hizo el último cambio y cuándo (UTC)
    public string? CambiadoPorId { get; set; }
    public Usuario? CambiadoPor { get; set; }
    public DateTime CambiadoEn { get; set; }
}
