using System.ComponentModel.DataAnnotations;

namespace SafeBand.api.Contracts;


public record GuardarPulseraRequest(

    [property: Required(ErrorMessage = "El campo 'identificadorBle' es obligatorio.")]
    [property: RegularExpression(@"^[Ss][Bb]-[A-Za-z0-9]{1,12}$",
        ErrorMessage = "El campo 'identificadorBle' debe tener el formato SB-XXXX (letras o números, máximo 15 caracteres).")]
    string? IdentificadorBle,


    [property: StringLength(40, ErrorMessage = "El campo 'uidNfc' es demasiado largo.")]
    string? UidNfc = null,

    int? AlumnoId = null,

    bool DelDia = false);   // pulsera del día (se asigna cada mañana) en vez de fija


public record AsignarPulseraRequest(int? AlumnoId);


public record PulseraResponse(
    int Id,
    string IdentificadorBle,
    string? UidNfc,
    bool Activa,
    DateTime FechaAlta,
    DateTime? UltimaLectura,
    int? AlumnoId,
    string? Alumno,
    bool DelDia);   


// ---------- Pulseras del día ----------

public record PulserasDelDiaResponse(
    List<PulseraDelDiaResponse> Pulseras,
    List<AlumnoSinPulsera> AlumnosSinPulsera);   // los que todavía no traen pulsera hoy (ni fija ni del día)

public record PulseraDelDiaResponse(
    int Id,
    string IdentificadorBle,
    bool TieneSticker,
    int? AlumnoId,
    string? Alumno,
    string? Grupo,
    DateTime? AsignadaDesde,
    DateTime? UltimaLectura);

public record AlumnoSinPulsera(int Id, string Nombre, string? Grupo, string? Matricula);

// La pulsera se indica por su Id o por el UID de su sticker (leído en la terminal)
public record AsignarDelDiaRequest(
    int? PulseraId,
    string? Uid,
    [property: Required(ErrorMessage = "Elige al alumno.")]
    int? AlumnoId);
