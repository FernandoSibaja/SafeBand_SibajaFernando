using System.ComponentModel.DataAnnotations;
using SafeBand.api.Models;

namespace SafeBand.api.Contracts;

public record IniciarBusquedaRequest(
    [property: Required(ErrorMessage = "El campo 'alumnoId' es obligatorio.")]
    int? AlumnoId);

public record BusquedaResponse(
    int Id,
    int AlumnoId,
    string Alumno,
    string? Pulsera,
    OrigenBusqueda Origen,
    DateTime Inicio,
    string? IniciadaPor,          // null si la inició un SOS
    DateTime? Fin,                // null mientras está activa
    bool PuedoTerminar);

// Lo que pide la pantalla de búsqueda cada segundo
public record BusquedaEnVivoResponse(
    BusquedaResponse Busqueda,
    UltimaDeteccion? Ultima,      // con las lecturas de los últimos 3 s
    List<NodoQueLoOye> Nodos);

public record NodoQueLoOye(
    string Codigo,
    string Zona,
    double? X,
    double? Y,
    int Rssi,                     // promedio en la ventana
    double Distancia,             // metros estimados por el RSSI
    DateTime Hora);
