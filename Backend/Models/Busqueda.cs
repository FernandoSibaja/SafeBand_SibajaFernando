namespace SafeBand.api.Models;

// Modo búsqueda (RF-23): mientras está activa, los nodos mandan la lectura de esa pulsera cada segundo
// y la página muestra el punto triangulado en vivo. Dura hasta que alguien la termina.
public class Busqueda
{
    public int Id { get; set; }

    public int AlumnoId { get; set; }
    public Alumno Alumno { get; set; } = null!;

    public OrigenBusqueda Origen { get; set; }
    public string? IniciadaPorId { get; set; }      // null si la inició un SOS
    public Usuario? IniciadaPor { get; set; }

    public DateTime Inicio { get; set; }
    public DateTime? Fin { get; set; }               // null mientras está activa
    public string? TerminadaPorId { get; set; }
    public Usuario? TerminadaPor { get; set; }
}

public enum OrigenBusqueda
{
    Manual,
    Sos,
}
