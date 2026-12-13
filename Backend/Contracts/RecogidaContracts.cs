using System.ComponentModel.DataAnnotations;
using SafeBand.api.Models;

namespace SafeBand.api.Contracts;

// ---------- Personas autorizadas (solo Administrador) ----------

public record GuardarAutorizadoRequest(
    [property: Required(ErrorMessage = "El campo 'nombre' es obligatorio.")]
    [property: StringLength(150, ErrorMessage = "El campo 'nombre' admite máximo 150 caracteres.")]
    string? Nombre,

    [property: Required(ErrorMessage = "Marca al menos un alumno al que pueda recoger.")]
    [property: MinLength(1, ErrorMessage = "Marca al menos un alumno al que pueda recoger.")]
    List<int>? AlumnoIds,

    [property: StringLength(50, ErrorMessage = "El campo 'parentesco' admite máximo 50 caracteres.")]
    string? Parentesco = null,

    [property: RegularExpression(@"^[0-9+\s\-()]{7,20}$",
        ErrorMessage = "El campo 'telefono' solo admite números, espacios, +, - y paréntesis (7 a 20 caracteres).")]
    string? Telefono = null,

    int? TutorId = null,
    DateOnly? VigenteHasta = null,
    string? UidNfc = null);       // tarjeta para la terminal de recogida

public record AutorizadoResponse(
    int Id,
    string Nombre,
    string? Parentesco,
    string? Telefono,
    string? UidNfc,
    int? TutorId,
    DateOnly? VigenteHasta,
    bool Vencida,                 // ya pasó VigenteHasta
    bool Bloqueada,               // PIN bloqueado por fallos (se desbloquea con un PIN nuevo o a los 15 min)
    bool Activa,
    List<AlumnoBreve> Alumnos);

public record AlumnoBreve(int Id, string Nombre);

// El PIN solo viaja una vez: al dar de alta o al generar uno nuevo
public record AutorizadoConPinResponse(AutorizadoResponse Autorizado, string Pin);

// ---------- Recogidas (personal de la escuela; el padre ve las de sus hijos) ----------

public record EntregarRequest(
    [property: Required(ErrorMessage = "El campo 'alumnoId' es obligatorio.")]
    int? AlumnoId,

    [property: Required(ErrorMessage = "Elige quién lo recoge.")]
    int? PersonaId,

    [property: Required(ErrorMessage = "Escribe el PIN de quien lo recoge.")]
    [property: RegularExpression(@"^[0-9]{4}$", ErrorMessage = "El PIN son 4 números.")]
    string? Pin);

public record RecogidaResponse(
    int Id,
    int AlumnoId,
    string Alumno,
    string? Grupo,
    int? PersonaId,
    string? Persona,
    string? Parentesco,
    DateTime Hora,
    ResultadoRecogida Resultado,
    string RegistradaPor);

// Pantalla "Recogidas": cada alumno activo con su recogida de hoy (o null) y quién puede recogerlo
public record AlumnoParaRecoger(
    int Id,
    string Nombre,
    string? Grupo,
    RecogidaResponse? Recogida,
    List<AutorizadoBreve> Autorizados);

public record AutorizadoBreve(int Id, string Nombre, string? Parentesco, bool Bloqueada);

// ---------- Terminal física de recogida (se identifica con el encabezado X-Clave-Terminal) ----------

public record TerminalLeidaRequest(
    [property: Required(ErrorMessage = "El campo 'terminal' es obligatorio.")]
    [property: StringLength(50)]
    string? Terminal,
    [property: Required(ErrorMessage = "El campo 'uid' es obligatorio.")]
    string? Uid);

// Qué es lo que se acercó: para el saludo en la pantalla ("Hola, Rosa")
public record TerminalLeidaResponse(string Tipo, string? Nombre, bool Bloqueada);   // Tipo: Persona, Pulsera o Desconocida

public record TerminalRecogidaRequest(
    [property: Required(ErrorMessage = "El campo 'terminal' es obligatorio.")]
    [property: StringLength(50)]
    string? Terminal,
    [property: Required(ErrorMessage = "Falta la tarjeta de quien recoge.")]
    string? Tarjeta,
    [property: Required(ErrorMessage = "Falta el PIN.")]
    [property: RegularExpression(@"^[0-9]{4}$", ErrorMessage = "El PIN son 4 números.")]
    string? Pin,
    [property: Required(ErrorMessage = "Falta la pulsera del niño.")]
    string? Pulsera);

// Respuesta corta para la pantalla de la terminal
public record TerminalRecogidaResponse(string Alumno, string Persona);
