using Dessti.Accesos.Domain.Access;

namespace Dessti.Accesos.Domain.Attendance;

/// <summary>Marca de un acceso, reducida a lo necesario para calcular asistencia.</summary>
public sealed record AccessPunch(AccessKind Kind, DateTimeOffset OccurredAtUtc);

/// <summary>
/// Motor de cálculo de asistencia. Es una función pura (sin base de datos ni reloj), por lo que es
/// totalmente determinista y fácil de probar. Reemplaza la lógica que vivía en stored procedures.
/// </summary>
public static class AttendanceCalculator
{
    /// <param name="date">Día local (en la zona horaria del tenant) que se evalúa.</param>
    /// <param name="timeZone">Zona horaria del tenant.</param>
    /// <param name="policyDay">Horario del día según la política; null si el empleado no tiene política.</param>
    /// <param name="isHoliday">Indica si el día es festivo.</param>
    /// <param name="punches">Accesos del empleado dentro de ese día local.</param>
    /// <param name="dayClosed">Indica si el día laboral ya terminó (para distinguir pendiente de falta).</param>
    public static AttendanceResult Calculate(
        DateOnly date,
        TimeZoneInfo timeZone,
        PolicyDay? policyDay,
        bool isHoliday,
        IReadOnlyCollection<AccessPunch> punches,
        bool dayClosed,
        IncidenceType? justification = null)
    {
        var result = CalculateCore(date, timeZone, policyDay, isHoliday, punches, dayClosed);

        // Incidencia aprobada (permiso, vacaciones, incapacidad o justificante): la falta o el retardo quedan justificados.
        if (justification is { } type && type.JustifiesDay()
            && (result.Status is AttendanceStatus.Absent or AttendanceStatus.Late
                || (result.Status == AttendanceStatus.Pending && result.FirstCheckInUtc is null)))
        {
            return result with { Status = AttendanceStatus.Justified, LateMinutes = 0, Justification = type };
        }

        return result;
    }

    private static AttendanceResult CalculateCore(
        DateOnly date,
        TimeZoneInfo timeZone,
        PolicyDay? policyDay,
        bool isHoliday,
        IReadOnlyCollection<AccessPunch> punches,
        bool dayClosed)
    {
        ArgumentNullException.ThrowIfNull(timeZone);
        ArgumentNullException.ThrowIfNull(punches);

        var ordered = punches.OrderBy(p => p.OccurredAtUtc).ToList();
        var firstIn = ordered.FirstOrDefault(p => p.Kind == AccessKind.CheckIn);
        var lastOut = ordered.LastOrDefault(p => p.Kind == AccessKind.CheckOut && (firstIn is null || p.OccurredAtUtc > firstIn.OccurredAtUtc));

        var (mealStart, mealEnd) = FindMeal(ordered, firstIn, lastOut);
        var worked = ComputeWorkedMinutes(firstIn, lastOut, mealStart, mealEnd);
        var missingCheckOut = firstIn is not null && lastOut is null && dayClosed;

        var isWorkday = policyDay is { IsWorkday: true };

        var mealOver = 0;
        if (policyDay is { MealMinutes: > 0 } && mealStart is not null && mealEnd is not null)
        {
            var taken = (int)Math.Floor((mealEnd.OccurredAtUtc - mealStart.OccurredAtUtc).TotalMinutes);
            mealOver = Math.Max(0, taken - policyDay.MealMinutes);
        }

        var earlyLeave = 0;
        if (isWorkday && !isHoliday && lastOut is not null)
        {
            // Con fecha completa: en turno nocturno la salida programada es al día siguiente.
            var localOut = TimeZoneInfo.ConvertTime(lastOut.OccurredAtUtc, timeZone).DateTime;
            earlyLeave = Math.Max(0, (int)Math.Floor((policyDay!.ScheduledEnd(date) - localOut).TotalMinutes));
        }

        Func<AttendanceStatus, int, int, AttendanceResult> build = (status, late, early) =>
            new AttendanceResult(
                status,
                firstIn?.OccurredAtUtc,
                lastOut?.OccurredAtUtc,
                worked,
                late,
                early,
                missingCheckOut,
                mealStart?.OccurredAtUtc,
                mealEnd?.OccurredAtUtc,
                mealOver);

        if (isHoliday)
        {
            return build(AttendanceStatus.Holiday, 0, 0);
        }

        // Sin política asignada no hay horario contra el cual evaluar: no es descanso, es un dato por completar.
        if (policyDay is null)
        {
            return build(AttendanceStatus.NoSchedule, 0, 0);
        }

        if (!isWorkday)
        {
            return build(AttendanceStatus.RestDay, 0, 0);
        }

        if (firstIn is null)
        {
            return build(dayClosed ? AttendanceStatus.Absent : AttendanceStatus.Pending, 0, earlyLeave) with { MissingCheckOut = false };
        }

        var localIn = TimeZoneInfo.ConvertTime(firstIn.OccurredAtUtc, timeZone).DateTime;
        var late = Math.Max(0, (int)Math.Floor((localIn - policyDay.ScheduledStart(date)).TotalMinutes));

        if (late <= policyDay.LateToleranceMinutes)
        {
            return build(AttendanceStatus.OnTime, 0, earlyLeave);
        }

        var status = late >= policyDay.AbsenceThresholdMinutes ? AttendanceStatus.Absent : AttendanceStatus.Late;
        return build(status, late, earlyLeave);
    }

    /// <summary>Primera comida completa del día: salida a comer y su regreso posterior, dentro de la jornada.</summary>
    private static (AccessPunch? Start, AccessPunch? End) FindMeal(List<AccessPunch> ordered, AccessPunch? firstIn, AccessPunch? lastOut)
    {
        var start = ordered.FirstOrDefault(p => p.Kind == AccessKind.MealStart && (firstIn is null || p.OccurredAtUtc > firstIn.OccurredAtUtc));
        if (start is null)
        {
            return (null, null);
        }

        var end = ordered.FirstOrDefault(p => p.Kind == AccessKind.MealEnd && p.OccurredAtUtc > start.OccurredAtUtc);
        if (end is not null && lastOut is not null && end.OccurredAtUtc > lastOut.OccurredAtUtc)
        {
            end = null;
        }

        return (start, end);
    }

    private static int ComputeWorkedMinutes(AccessPunch? firstIn, AccessPunch? lastOut, AccessPunch? mealStart, AccessPunch? mealEnd)
    {
        if (firstIn is null || lastOut is null)
        {
            return 0;
        }

        var total = lastOut.OccurredAtUtc - firstIn.OccurredAtUtc;
        if (mealStart is not null && mealEnd is not null)
        {
            total -= mealEnd.OccurredAtUtc - mealStart.OccurredAtUtc;
        }

        return Math.Max(0, (int)Math.Floor(total.TotalMinutes));
    }
}
