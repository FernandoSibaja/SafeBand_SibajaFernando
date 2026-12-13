namespace SafeBand.api.Models;

// Persona que puede recoger a uno o varios alumnos (un tutor, la abuela, el chofer…).
// La da de alta el Administrador. Se identifica en la salida con su PIN de 4 dígitos.
public class PersonaAutorizada
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Parentesco { get; set; }          // "Abuela", "Chofer"…
    public string? Telefono { get; set; }
    public string? UidNfc { get; set; }              // su tarjeta NFC para la terminal de recogida (opcional)

    public int? TutorId { get; set; }                // si también es tutor registrado
    public Tutor? Tutor { get; set; }

    public string PinHash { get; set; } = string.Empty;   // el PIN nunca se guarda en claro
    public int FallosPin { get; set; }                     // PIN equivocado seguidos
    public DateTime? BloqueadaHasta { get; set; }          // tras 5 fallos, 15 min sin poder usarse

    public DateOnly? VigenteHasta { get; set; }      // null = sin fecha límite
    public bool Activa { get; set; } = true;
    public DateTime FechaAlta { get; set; }

    public List<AutorizacionRecogida> Alumnos { get; set; } = [];
}

// A quién puede recoger cada persona autorizada
public class AutorizacionRecogida
{
    public int PersonaId { get; set; }
    public PersonaAutorizada Persona { get; set; } = null!;
    public int AlumnoId { get; set; }
    public Alumno Alumno { get; set; } = null!;
}

// Cada intento de entregar a un niño: los exitosos y los rechazados (quedan como evidencia)
public class Recogida
{
    public int Id { get; set; }
    public int AlumnoId { get; set; }
    public Alumno Alumno { get; set; } = null!;
    public int? PersonaId { get; set; }
    public PersonaAutorizada? Persona { get; set; }

    public DateTime Hora { get; set; }
    public ResultadoRecogida Resultado { get; set; }
    public string? RegistradaPorId { get; set; }     // quién de la escuela lo entregó (desde la página)
    public Usuario? RegistradaPor { get; set; }
    public string? Terminal { get; set; }            // o en qué terminal física se registró
}

public enum ResultadoRecogida
{
    Entregado,
    PinIncorrecto,
    Bloqueada,      // la persona tenía el PIN bloqueado por fallos
    NoAutorizada,   // la persona no está autorizada para ese niño (o ya venció)
}
