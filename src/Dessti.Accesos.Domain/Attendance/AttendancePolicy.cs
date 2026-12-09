using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Attendance;

/// <summary>Horario y tolerancias de un día de la semana.</summary>
/// <param name="MealMinutes">Duración permitida de la comida; 0 si la política no define comida.</param>
public sealed record PolicyDay(
    DayOfWeek Day,
    bool IsWorkday,
    TimeOnly Start,
    TimeOnly End,
    int LateToleranceMinutes,
    int AbsenceThresholdMinutes,
    int MealMinutes = 0)
{
    /// <summary>Turno nocturno: la salida es al día siguiente (por ejemplo, 22:00 a 06:00).</summary>
    public bool IsOvernight => IsWorkday && End <= Start;

    /// <summary>Duración del turno de entrada a salida (TimeOnly resta dando la vuelta a la medianoche).</summary>
    public int ShiftMinutes => IsWorkday ? (int)(End - Start).TotalMinutes : 0;

    /// <summary>Minutos de trabajo programados: el turno menos la comida.</summary>
    public int ScheduledMinutes => IsWorkday ? Math.Max(0, ShiftMinutes - MealMinutes) : 0;

    /// <summary>Hora local programada de entrada del día laboral indicado.</summary>
    public DateTime ScheduledStart(DateOnly date) => date.ToDateTime(Start);

    /// <summary>Hora local programada de salida; en turno nocturno cae al día siguiente.</summary>
    public DateTime ScheduledEnd(DateOnly date) => (IsOvernight ? date.AddDays(1) : date).ToDateTime(End);
}

/// <summary>Política de asistencia: horario semanal con tolerancias de retardo y falta.</summary>
public sealed class AttendancePolicy : TenantEntity
{
    private readonly List<PolicyDay> _days = [];

    private AttendancePolicy() => Name = string.Empty;

    public string Name { get; private set; }
    public bool IsActive { get; private set; } = true;
    public IReadOnlyList<PolicyDay> Days => _days;

    public static Result<AttendancePolicy> Create(Guid tenantId, string name, IEnumerable<PolicyDay> days)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return new Error("policy.name_required", "El nombre de la política es obligatorio.");
        }

        var list = days.ToList();
        if (list.Select(d => d.Day).Distinct().Count() != list.Count)
        {
            return new Error("policy.duplicate_day", "Hay días de la semana repetidos.");
        }

        var workdays = list.Where(d => d.IsWorkday).ToList();
        foreach (var day in workdays)
        {
            if (day.End == day.Start)
            {
                return new Error("policy.invalid_hours", $"En {day.Day} la hora de salida debe ser distinta a la de entrada.");
            }

            // Turno nocturno: su día laboral se extiende hasta el mediodía siguiente.
            if (day.IsOvernight && day.End > OvernightCutoff)
            {
                return new Error(
                    "policy.invalid_overnight",
                    $"En {day.Day}: un turno nocturno debe terminar a más tardar a las 12:00 del día siguiente.");
            }

            // El día que sigue a un turno nocturno empieza a mediodía: su turno no puede iniciar antes de las 14:00.
            var previous = list.FirstOrDefault(d => d.Day == (DayOfWeek)(((int)day.Day + 6) % 7));
            if (previous is { IsOvernight: true } && day.Start < OvernightEarliestStart)
            {
                return new Error(
                    "policy.invalid_after_overnight",
                    $"En {day.Day}: después de un turno nocturno, el siguiente turno debe iniciar a partir de las 14:00.");
            }

            if (day.LateToleranceMinutes < 0 || day.AbsenceThresholdMinutes < day.LateToleranceMinutes)
            {
                return new Error("policy.invalid_tolerance", $"En {day.Day} la tolerancia de falta debe ser mayor o igual a la de retardo.");
            }

            if (day.MealMinutes < 0 || day.MealMinutes > 240 || day.MealMinutes >= day.ShiftMinutes)
            {
                return new Error("policy.invalid_meal", $"En {day.Day} la comida debe durar entre 0 y 240 minutos y ser menor que la jornada.");
            }
        }

        var policy = new AttendancePolicy { TenantId = tenantId, Name = name.Trim() };
        policy._days.AddRange(list);
        return policy;
    }

    public PolicyDay? DayFor(DayOfWeek day) => _days.FirstOrDefault(d => d.Day == day);

    /// <summary>Hora de corte del día laboral en políticas con turno nocturno.</summary>
    public static readonly TimeOnly OvernightCutoff = new(12, 0);

    /// <summary>El turno que sigue a uno nocturno no puede iniciar antes de esta hora (deja margen tras el corte).</summary>
    public static readonly TimeOnly OvernightEarliestStart = new(14, 0);



    /// <summary>Reemplaza el nombre y el horario completo. La validación es la misma que en el alta.</summary>
    public Result Update(string name, IEnumerable<PolicyDay> days)
    {
        var validated = Create(TenantId, name, days);
        if (validated.IsFailure)
        {
            return validated.Error!;
        }

        Name = validated.Value.Name;
        _days.Clear();
        _days.AddRange(validated.Value.Days);
        return Result.Success();
    }
}
