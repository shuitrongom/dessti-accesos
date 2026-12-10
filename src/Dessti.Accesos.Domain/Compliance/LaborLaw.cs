namespace Dessti.Accesos.Domain.Compliance;

/// <summary>
/// Límites de jornada de la Ley Federal del Trabajo con la reforma publicada en el DOF el 1 de mayo de 2026
/// (arts. 61, 66 y 68 y transitorios). La reducción es gradual por año calendario.
/// </summary>
public static class LaborLaw
{
    public const int MaxOvertimeHoursPerDay = 4;
    public const int MaxOvertimeDaysPerWeek = 4;

    /// <summary>Jornada total diaria (ordinaria + extra) máxima.</summary>
    public const int MaxTotalHoursPerDay = 12;

    /// <summary>Jornada ordinaria máxima semanal: 48 h en 2026, 46 en 2027, 44 en 2028, 42 en 2029 y 40 desde 2030.</summary>
    public static int MaxWeeklyHours(int year) => year switch
    {
        <= 2026 => 48,
        2027 => 46,
        2028 => 44,
        2029 => 42,
        _ => 40,
    };

    /// <summary>Tope semanal de horas extra pagadas al doble: 9 en 2026 y 2027, 10 en 2028, 11 en 2029 y 12 desde 2030.</summary>
    public static int MaxWeeklyOvertimeHours(int year) => year switch
    {
        <= 2027 => 9,
        2028 => 10,
        2029 => 11,
        _ => 12,
    };

    /// <summary>Lunes de la semana que contiene la fecha (semanas de lunes a domingo).</summary>
    public static DateOnly WeekStart(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
}

/// <summary>Un día de la semana evaluada.</summary>
/// <param name="ScheduledMinutes">Minutos programados por la política (0 en descanso, festivo o sin política).</param>
/// <param name="IsWorkday">Día laboral según la política y no festivo.</param>
/// <param name="AuthorizedOvertimeMinutes">Minutos de tiempo extra autorizados por incidencia aprobada.</param>
/// <param name="Overtime">Reglas de tiempo extra de la política del día; null = las de siempre (todo el excedente cuenta).</param>
public sealed record ComplianceDayInput(
    DateOnly Date,
    int WorkedMinutes,
    int ScheduledMinutes,
    bool IsWorkday,
    int AuthorizedOvertimeMinutes = 0,
    Attendance.OvertimeRules? Overtime = null);

public enum ComplianceLevel
{
    Ok,

    /// <summary>Cerca de un límite (90 % o más de la jornada legal o del tope de extras).</summary>
    Warning,

    Violation,
}

public sealed record ComplianceFinding(string Code, string Message, ComplianceLevel Level, DateOnly? Date = null);

/// <param name="OrdinaryMinutes">Tiempo dentro del horario programado.</param>
/// <param name="DoubleMinutes">Tiempo extra dentro de los topes (se paga al doble).</param>
/// <param name="TripleMinutes">Tiempo extra que excede los topes (se paga al triple).</param>
/// <param name="RestDayMinutes">Tiempo trabajado en descanso o festivo (prima aparte; no se cuenta como extra).</param>
/// <param name="UnauthorizedOvertimeMinutes">Parte del tiempo extra sin autorización aprobada.</param>
public sealed record WeekCompliance(
    DateOnly WeekStart,
    int WorkedMinutes,
    int OrdinaryMinutes,
    int DoubleMinutes,
    int TripleMinutes,
    int RestDayMinutes,
    int AuthorizedOvertimeMinutes,
    int UnauthorizedOvertimeMinutes,
    int LegalWeeklyMinutes,
    int OvertimeCapMinutes,
    int DaysWithOvertime,
    ComplianceLevel Level,
    IReadOnlyList<ComplianceFinding> Findings)
{
    public int OvertimeMinutes => DoubleMinutes + TripleMinutes;
}

/// <summary>
/// Clasifica el tiempo de una semana según la LFT. Función pura: sin base de datos ni reloj.
/// El tiempo extra de cada día es lo trabajado por encima de lo programado; además, si la jornada ordinaria
/// semanal rebasa el máximo legal, ese excedente también es extra. Se paga al doble mientras no se rebasen
/// 4 h por día, 4 días por semana y el tope semanal del año; lo demás se paga al triple.
/// </summary>
public static class OvertimeCalculator
{
    public static WeekCompliance Evaluate(DateOnly weekStart, IReadOnlyList<ComplianceDayInput> days, bool isMinor)
    {
        ArgumentNullException.ThrowIfNull(days);

        var year = weekStart.AddDays(3).Year; // el año de la semana es el de su jueves (como ISO 8601)
        var legal = LaborLaw.MaxWeeklyHours(year) * 60;
        var cap = LaborLaw.MaxWeeklyOvertimeHours(year) * 60;
        var findings = new List<ComplianceFinding>();

        var ordered = days.OrderBy(d => d.Date).ToList();
        var doubleUsed = 0;
        var triple = 0;
        var daysWithDouble = 0;
        var daysWithOvertime = 0;
        var ordinary = 0;
        var restDay = 0;
        var authorizedUsed = 0;
        var overtimeTotal = 0;
        var unauthorizedSkipped = 0;

        foreach (var day in ordered)
        {
            if (day.WorkedMinutes > LaborLaw.MaxTotalHoursPerDay * 60)
            {
                findings.Add(new ComplianceFinding(
                    "day.over_12h",
                    $"Jornada de {Hours(day.WorkedMinutes)} el {day.Date:dd/MM}: rebasa las {LaborLaw.MaxTotalHoursPerDay} h diarias permitidas.",
                    ComplianceLevel.Violation,
                    day.Date));
            }

            if (!day.IsWorkday)
            {
                restDay += day.WorkedMinutes;
                continue;
            }

            ordinary += Math.Min(day.WorkedMinutes, day.ScheduledMinutes);
            var rules = day.Overtime ?? Attendance.OvertimeRules.Default;

            // Mínimo y redondeo de la política; si exige autorización, solo lo autorizado es pagable.
            var extra = rules.Apply(Math.Max(0, day.WorkedMinutes - day.ScheduledMinutes));
            if (rules.RequireAuthorization)
            {
                unauthorizedSkipped += Math.Max(0, extra - day.AuthorizedOvertimeMinutes);
                extra = Math.Min(extra, day.AuthorizedOvertimeMinutes);
            }

            if (extra == 0)
            {
                continue;
            }

            daysWithOvertime++;
            overtimeTotal += extra;
            authorizedUsed += Math.Min(extra, day.AuthorizedOvertimeMinutes);

            if (extra > LaborLaw.MaxOvertimeHoursPerDay * 60)
            {
                findings.Add(new ComplianceFinding(
                    "day.over_4h_extra",
                    $"{Hours(extra)} de tiempo extra el {day.Date:dd/MM}: el máximo es {LaborLaw.MaxOvertimeHoursPerDay} h por día.",
                    ComplianceLevel.Violation,
                    day.Date));
            }

            // Dentro de los topes se paga doble; el resto, triple.
            var allowedToday = daysWithDouble < LaborLaw.MaxOvertimeDaysPerWeek
                ? Math.Min(LaborLaw.MaxOvertimeHoursPerDay * 60, cap - doubleUsed)
                : 0;
            var asDouble = Math.Clamp(extra, 0, Math.Max(0, allowedToday));
            if (asDouble > 0)
            {
                daysWithDouble++;
            }

            doubleUsed += asDouble;
            triple += extra - asDouble;
        }

        // Jornada ordinaria pactada por encima del máximo legal: el excedente también es tiempo extra.
        if (ordinary > legal)
        {
            var excess = ordinary - legal;
            findings.Add(new ComplianceFinding(
                "week.over_legal",
                $"La jornada ordinaria de la semana ({Hours(ordinary)}) rebasa el máximo legal de {Hours(legal)} para {year}; revisa la política.",
                ComplianceLevel.Violation));
            ordinary = legal;
            overtimeTotal += excess;
            var asDouble = Math.Max(0, Math.Min(excess, cap - doubleUsed));
            doubleUsed += asDouble;
            triple += excess - asDouble;
        }
        else if (ordinary >= legal * 0.9)
        {
            findings.Add(new ComplianceFinding(
                "week.near_legal",
                $"Lleva {Hours(ordinary)} de {Hours(legal)} permitidas en la semana.",
                ComplianceLevel.Warning));
        }

        if (daysWithOvertime > LaborLaw.MaxOvertimeDaysPerWeek)
        {
            findings.Add(new ComplianceFinding(
                "week.over_4_days",
                $"Tiempo extra en {daysWithOvertime} días: el máximo es {LaborLaw.MaxOvertimeDaysPerWeek} días por semana.",
                ComplianceLevel.Violation));
        }

        if (triple > 0)
        {
            findings.Add(new ComplianceFinding(
                "week.triple",
                $"{Hours(triple)} de tiempo extra rebasan los topes y se pagan al triple.",
                ComplianceLevel.Violation));
        }
        else if (doubleUsed > 0 && doubleUsed >= cap * 0.9)
        {
            findings.Add(new ComplianceFinding(
                "week.near_cap",
                $"Lleva {Hours(doubleUsed)} de las {Hours(cap)} extra permitidas en la semana.",
                ComplianceLevel.Warning));
        }

        if (isMinor && overtimeTotal + unauthorizedSkipped > 0)
        {
            findings.Add(new ComplianceFinding(
                "minor.overtime",
                "Es menor de 18 años: la ley prohíbe que trabaje tiempo extra.",
                ComplianceLevel.Violation));
        }

        // Al menos un día de descanso por cada seis de trabajo.
        if (ordered.Count >= 7 && ordered.All(d => d.WorkedMinutes > 0))
        {
            findings.Add(new ComplianceFinding(
                "week.no_rest",
                "Trabajó los siete días de la semana: debe tener al menos un día de descanso.",
                ComplianceLevel.Violation));
        }

        var level = findings.Any(f => f.Level == ComplianceLevel.Violation)
            ? ComplianceLevel.Violation
            : findings.Count > 0 ? ComplianceLevel.Warning : ComplianceLevel.Ok;

        return new WeekCompliance(
            weekStart,
            ordered.Sum(d => d.WorkedMinutes),
            ordinary,
            doubleUsed,
            triple,
            restDay,
            authorizedUsed,
            Math.Max(0, overtimeTotal - authorizedUsed) + unauthorizedSkipped,
            legal,
            cap,
            daysWithOvertime,
            level,
            findings);
    }

    private static string Hours(int minutes) =>
        minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60:00} min";
}
