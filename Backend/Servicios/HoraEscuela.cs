namespace SafeBand.api.Servicios;

/// <summary>Hora local de la escuela (Escuela:ZonaHoraria). El horario de clases está en Horarios.</summary>
public static class HoraEscuela
{
    public static DateTime Local(DateTime utc, IConfiguration config) =>
        Zona(config) is { } tz
            ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz)
            : utc.AddHours(-7);

    public static DateTime Utc(DateTime local, IConfiguration config) =>
        Zona(config) is { } tz
            ? TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), tz)
            : local.AddHours(7);

    private static TimeZoneInfo? Zona(IConfiguration config)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(config["Escuela:ZonaHoraria"] ?? "America/Tijuana"); }
        catch (TimeZoneNotFoundException) { return null; }
    }
}
