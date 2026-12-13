namespace SafeBand.api.Models;

public class Pulsera
{
    public int Id { get; set; }

    public string IdentificadorBle { get; set; } = string.Empty;

    public string? UidNfc { get; set; }

    public int? AlumnoId { get; set; }
    public Alumno? Alumno { get; set; }

    // Pulsera "del día": se queda en la escuela; cada mañana se le asigna a un niño y se libera al entregarlo.
    // Las demás son fijas (el niño tiene la suya).
    public bool DelDia { get; set; }
    public DateTime? AsignadaDesde { get; set; }   // desde cuándo la trae el niño actual (solo las del día)

    public bool Activa { get; set; } = true;
    public DateTime FechaAlta { get; set; }

    public DateTime? UltimaLectura { get; set; }
}
