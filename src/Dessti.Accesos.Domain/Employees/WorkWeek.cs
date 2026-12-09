using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Employees;

/// <summary>Dónde debe registrar su asistencia el empleado un día concreto.</summary>
public enum WorkMode
{
    /// <summary>En su sede asignada; aplica la geocerca y el modo estricto de la sede.</summary>
    Office,

    /// <summary>Desde su domicilio (home office): geocerca estricta alrededor de su casa.</summary>
    Home,

    /// <summary>Sin restricción de ubicación (trabajo de campo, viajes).</summary>
    Anywhere,
}

/// <summary>
/// Modalidad de trabajo por día de la semana (por ejemplo: lunes a miércoles en oficina, jueves y viernes en casa).
/// Inmutable. Se persiste como 7 letras de domingo a sábado: O = oficina, H = casa, A = libre.
/// </summary>
public sealed record WorkWeek
{
    public static readonly WorkWeek AllOffice = new("OOOOOOO");

    private WorkWeek(string code) => Code = code;

    /// <summary>Representación persistida: 7 caracteres, índice = <see cref="DayOfWeek"/>.</summary>
    public string Code { get; }

    public WorkMode For(DayOfWeek day) => Code[(int)day] switch
    {
        'H' => WorkMode.Home,
        'A' => WorkMode.Anywhere,
        _ => WorkMode.Office,
    };

    public bool UsesHome => Code.Contains('H', StringComparison.Ordinal);

    public static Result<WorkWeek> FromCode(string? code)
    {
        if (code is not { Length: 7 } || code.Any(c => c is not ('O' or 'H' or 'A')))
        {
            return new Error("workweek.invalid", "La modalidad semanal no es válida.");
        }

        return new WorkWeek(code);
    }

    public static WorkWeek From(IReadOnlyDictionary<DayOfWeek, WorkMode> modes)
    {
        var chars = new char[7];
        for (var day = 0; day < 7; day++)
        {
            chars[day] = modes.GetValueOrDefault((DayOfWeek)day, WorkMode.Office) switch
            {
                WorkMode.Home => 'H',
                WorkMode.Anywhere => 'A',
                _ => 'O',
            };
        }

        return new WorkWeek(new string(chars));
    }
}

/// <summary>Domicilio del empleado para home office, con su propia geocerca.</summary>
public sealed record HomeLocation
{
    public const int MinRadiusMeters = WorkSite.MinRadiusMeters;
    public const int MaxRadiusMeters = 1000;
    public const int MaxAddressLength = WorkSite.MaxAddressLength;

    private HomeLocation(string address, double latitude, double longitude, int radiusMeters)
    {
        Address = address;
        Latitude = latitude;
        Longitude = longitude;
        RadiusMeters = radiusMeters;
    }

    public string Address { get; }
    public double Latitude { get; }
    public double Longitude { get; }
    public int RadiusMeters { get; }

    public static Result<HomeLocation> Create(string address, double latitude, double longitude, int radiusMeters)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return new Error("home.address_required", "Indica la dirección del domicilio.");
        }

        if (address.Length > MaxAddressLength)
        {
            return new Error("home.address_too_long", $"La dirección admite como máximo {MaxAddressLength} caracteres.");
        }

        if (latitude is < -90 or > 90 || longitude is < -180 or > 180 || double.IsNaN(latitude) || double.IsNaN(longitude))
        {
            return new Error("home.coordinates_invalid", "Las coordenadas del domicilio no son válidas.");
        }

        // Un domicilio no necesita un radio de kilómetros: más de 1 km dejaría de comprobar algo útil.
        if (radiusMeters is < MinRadiusMeters or > MaxRadiusMeters)
        {
            return new Error("home.radius_invalid", $"El radio del domicilio debe estar entre {MinRadiusMeters} y {MaxRadiusMeters} metros.");
        }

        return new HomeLocation(address.Trim(), latitude, longitude, radiusMeters);
    }

    public double DistanceTo(double latitude, double longitude) =>
        Services.GeoMath.DistanceMeters(Latitude, Longitude, latitude, longitude);
}
