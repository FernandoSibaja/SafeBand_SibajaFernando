using System.Text.RegularExpressions;

namespace SafeBand.api.Servicios;

public static class Nfc
{
    /// <summary>"04:a1 b2-c3" → "04A1B2C3". Error si no es hexadecimal de 8 a 20 caracteres.</summary>
    public static (string? Uid, string? Error) Normalizar(string? texto, string campo = "uidNfc")
    {
        if (string.IsNullOrWhiteSpace(texto)) return (null, null);
        var limpio = Regex.Replace(texto, @"[\s:\-]", "").ToUpperInvariant();
        if (!Regex.IsMatch(limpio, "^[0-9A-F]{8,20}$"))
            return (null, $"El campo '{campo}' debe ser hexadecimal (ej. 04A1B2C3D4E5F6).");
        return (limpio, null);
    }

    // Última tarjeta o sticker que se acercó a una terminal: la página la usa para asignarla
    // ("Leer de la terminal") sin tener que copiar el número a mano. Solo en memoria.
    public record Leida(string Uid, string Terminal, DateTime Hora);
    private static Leida? ultima;
    public static void Registrar(string uid, string terminal) => ultima = new Leida(uid, terminal, DateTime.UtcNow);
    public static Leida? Ultima => ultima;
}
