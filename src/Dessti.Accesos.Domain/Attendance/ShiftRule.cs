using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Attendance;

/// <summary>
/// Asignación del rol de turnos que no termina en una fecha: aplica desde <see cref="StartDate"/> en adelante (por
/// ejemplo, "esta persona queda en turno nocturno de ahora en adelante") hasta que se quite. Es la versión "permanente"
/// de <see cref="ShiftAssignment"/>, que cubre un solo día.
///
/// Prioridad al resolver el horario de un día: asignación de ese día &gt; regla permanente vigente (la que empezó más
/// recientemente) &gt; política habitual del empleado. Quitarla no borra el pasado: se le pone fecha de fin.
/// </summary>
public sealed class ShiftRule : TenantEntity
{
    private ShiftRule()
    {
    }

    public Guid EmployeeId { get; private set; }
    public DateOnly StartDate { get; private set; }

    /// <summary>Último día en que aplica; null mientras siga vigente (permanente).</summary>
    public DateOnly? EndDate { get; private set; }

    /// <summary>Política del día; null = descanso.</summary>
    public Guid? PolicyId { get; private set; }

    /// <summary>
    /// Días de la semana a los que aplica: 7 caracteres '1'/'0' de domingo a sábado (índice = <see cref="DayOfWeek"/>).
    /// Null = todos los días.
    /// </summary>
    public string? WeekdaysCode { get; private set; }

    public string? Note { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public bool IsRestDay => PolicyId is null;

    public static Result<ShiftRule> Create(
        Guid tenantId,
        Guid employeeId,
        DateOnly startDate,
        Guid? policyId,
        IReadOnlyCollection<DayOfWeek>? weekdays,
        string? note,
        DateTimeOffset nowUtc)
    {
        if (note is { Length: > ShiftAssignment.MaxNoteLength })
        {
            return new Error("shift.note_too_long", $"La nota admite hasta {ShiftAssignment.MaxNoteLength} caracteres.");
        }

        return new ShiftRule
        {
            TenantId = tenantId,
            EmployeeId = employeeId,
            StartDate = startDate,
            PolicyId = policyId,
            WeekdaysCode = CodeOf(weekdays),
            Note = Clean(note),
            UpdatedAtUtc = nowUtc,
        };
    }

    /// <summary>Código persistido de los días elegidos; null si no se eligió ninguno o se eligieron los siete.</summary>
    public static string? CodeOf(IReadOnlyCollection<DayOfWeek>? weekdays)
    {
        if (weekdays is not { Count: > 0 })
        {
            return null;
        }

        var chars = new char[7];
        for (var day = 0; day < 7; day++)
        {
            chars[day] = weekdays.Contains((DayOfWeek)day) ? '1' : '0';
        }

        var code = new string(chars);
        return code == "1111111" ? null : code;
    }

    public bool Covers(DateOnly date) =>
        date >= StartDate
        && (EndDate is null || date <= EndDate)
        && (WeekdaysCode is null || WeekdaysCode[(int)date.DayOfWeek] == '1');

    /// <summary>Cambia la política o el descanso y la deja vigente de nuevo (sin fecha de fin).</summary>
    public void Change(Guid? policyId, string? note, DateTimeOffset nowUtc)
    {
        PolicyId = policyId;
        Note = Clean(note);
        EndDate = null;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Termina la regla: deja de aplicar después de ese día.</summary>
    public void EndOn(DateOnly lastDay, DateTimeOffset nowUtc)
    {
        EndDate = lastDay;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>De varias reglas que cubren un día gana la que empezó más recientemente (y, a igual inicio, la modificada después).</summary>
    public static ShiftRule? Winner(IEnumerable<ShiftRule> rules, DateOnly date) =>
        rules.Where(r => r.Covers(date)).OrderByDescending(r => r.StartDate).ThenByDescending(r => r.UpdatedAtUtc).FirstOrDefault();

    private static string? Clean(string? note) =>
        string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(note.Trim().Length, ShiftAssignment.MaxNoteLength)];
}
