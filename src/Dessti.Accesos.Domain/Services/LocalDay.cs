namespace Dessti.Accesos.Domain.Services;

/// <summary>Conversión entre instantes UTC y "día laboral local" de una empresa.</summary>
public static class LocalDay
{
    public static DateOnly Of(DateTimeOffset utc, TimeZoneInfo tz) => Of(utc, tz, TimeOnly.MinValue);

    /// <summary>
    /// Día laboral al que pertenece un instante, según la hora de corte. Con corte a mediodía (turno nocturno),
    /// las 03:00 del martes pertenecen al día laboral del lunes.
    /// </summary>
    public static DateOnly Of(DateTimeOffset utc, TimeZoneInfo tz, TimeOnly cutoff) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, tz).DateTime - cutoff.ToTimeSpan());

    /// <summary>Inicio (inclusive) y fin (exclusivo) del día local, expresados en UTC.</summary>
    public static (DateTimeOffset StartUtc, DateTimeOffset EndUtc) BoundsUtc(DateOnly date, TimeZoneInfo tz) =>
        BoundsUtc(date, tz, TimeOnly.MinValue);

    /// <summary>Inicio y fin del día laboral con hora de corte, expresados en UTC.</summary>
    public static (DateTimeOffset StartUtc, DateTimeOffset EndUtc) BoundsUtc(DateOnly date, TimeZoneInfo tz, TimeOnly cutoff)
    {
        var start = ToUtc(date.ToDateTime(cutoff), tz);
        var end = ToUtc(date.AddDays(1).ToDateTime(cutoff), tz);
        return (start, end);
    }

    /// <summary>Convierte una fecha y hora local de la empresa a UTC.</summary>
    public static DateTimeOffset ToUtc(DateTime localUnspecified, TimeZoneInfo tz)
    {
        var unspecified = DateTime.SpecifyKind(localUnspecified, DateTimeKind.Unspecified);
        var offset = tz.GetUtcOffset(unspecified);
        return new DateTimeOffset(unspecified, offset).ToUniversalTime();
    }
}
