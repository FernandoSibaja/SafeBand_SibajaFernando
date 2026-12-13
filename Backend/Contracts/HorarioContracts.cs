namespace SafeBand.api.Contracts;

/// <summary>Horas como texto "HH:mm" (hora local de la escuela).</summary>
public record HorarioEscuelaDto(string Entrada, string Salida, string Abre, string Cierra);

/// <summary>Horario de hoy de un alumno. Especial = su padre o el personal capturó uno distinto al normal.</summary>
public record HorarioHoy(string Entrada, string Salida, bool Especial);

/// <summary>GET /api/alumnos/{id}/horario: siempre los 5 días (lunes = 1 … viernes = 5).</summary>
public record HorarioAlumnoResponse(int AlumnoId, string Alumno, HorarioEscuelaDto Escuela, List<DiaHorarioResponse> Dias);

/// <summary>Entrada/Salida null = la normal de la escuela.</summary>
public record DiaHorarioResponse(int Dia, string Nombre, string? Entrada, string? Salida, string? CambiadoPor, DateTime? CambiadoEn);

/// <summary>PUT /api/alumnos/{id}/horario: la semana completa; un día que no venga (o sin horas) vuelve al horario normal.</summary>
public record GuardarHorarioRequest(List<DiaHorarioRequest>? Dias);

public record DiaHorarioRequest(int Dia, string? Entrada, string? Salida);
