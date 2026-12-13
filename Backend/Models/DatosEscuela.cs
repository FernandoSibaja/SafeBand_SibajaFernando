namespace SafeBand.api.Models;
public class DatosEscuela
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Telefono { get; set; }

    // Horario normal de clases (lunes a viernes). Null = el de appsettings (Escuela:Entrada / Escuela:Salida).
    public TimeOnly? Entrada { get; set; }
    public TimeOnly? Salida { get; set; }

    // Horas en que la escuela está abierta: el horario que capture un padre debe quedar dentro.
    public TimeOnly? Abre { get; set; }
    public TimeOnly? Cierra { get; set; }
}
