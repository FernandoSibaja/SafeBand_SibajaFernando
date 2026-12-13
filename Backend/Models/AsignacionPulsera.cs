namespace SafeBand.api.Models;

// Historial de las pulseras del día: qué pulsera trajo cada niño, de qué hora a qué hora.
public class AsignacionPulsera
{
    public int Id { get; set; }

    public int PulseraId { get; set; }
    public Pulsera Pulsera { get; set; } = null!;
    public int AlumnoId { get; set; }
    public Alumno Alumno { get; set; } = null!;

    public DateTime Inicio { get; set; }
    public string? AsignadaPorId { get; set; }
    public Usuario? AsignadaPor { get; set; }

    public DateTime? Fin { get; set; }               // null mientras el niño la trae
    public MotivoLiberacion? Motivo { get; set; }
    public string? LiberadaPorId { get; set; }       // null si se liberó sola (recogida en la terminal o fin del día)
    public Usuario? LiberadaPor { get; set; }
}

public enum MotivoLiberacion
{
    Manual,      // alguien del personal la quitó (ej. se cambió por otra)
    Recogida,    // al entregar al niño
    FinDelDia,   // la liberó el sistema después de la salida
}
