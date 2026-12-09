using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Attendance;

public enum AttendanceStatus
{
    /// <summary>El día laboral aún no termina y no hay entrada.</summary>
    Pending = 0,
    OnTime = 1,
    Late = 2,
    Absent = 3,
    Holiday = 4,
    RestDay = 5,

    /// <summary>El empleado no tiene una política de asistencia asignada.</summary>
    NoSchedule = 6,

    /// <summary>Falta o retardo cubiertos por una incidencia aprobada (permiso, vacaciones, incapacidad, justificante).</summary>
    Justified = 7,
}

/// <summary>Resultado calculado de asistencia de un empleado en un día local. Es único por empleado y fecha.</summary>
public sealed class AttendanceDay : TenantEntity
{
    private AttendanceDay()
    {
    }

    public Guid EmployeeId { get; private set; }
    public DateOnly Date { get; private set; }
    public AttendanceStatus Status { get; private set; }
    public DateTimeOffset? FirstCheckInUtc { get; private set; }
    public DateTimeOffset? MealStartUtc { get; private set; }
    public DateTimeOffset? MealEndUtc { get; private set; }
    public DateTimeOffset? LastCheckOutUtc { get; private set; }
    public int WorkedMinutes { get; private set; }
    public int LateMinutes { get; private set; }
    public int EarlyLeaveMinutes { get; private set; }

    /// <summary>Minutos de comida por encima de lo permitido por la política.</summary>
    public int MealOverMinutes { get; private set; }

    public bool MissingCheckOut { get; private set; }

    /// <summary>Tipo de incidencia que justifica el día (solo con estatus Justificado).</summary>
    public IncidenceType? Justification { get; private set; }

    public DateTimeOffset CalculatedAtUtc { get; private set; }

    public static AttendanceDay From(Guid tenantId, Guid employeeId, DateOnly date, AttendanceResult result, DateTimeOffset nowUtc)
    {
        var day = new AttendanceDay { TenantId = tenantId, EmployeeId = employeeId, Date = date };
        day.Apply(result, nowUtc);
        return day;
    }

    public void Apply(AttendanceResult result, DateTimeOffset nowUtc)
    {
        Status = result.Status;
        FirstCheckInUtc = result.FirstCheckInUtc;
        MealStartUtc = result.MealStartUtc;
        MealEndUtc = result.MealEndUtc;
        LastCheckOutUtc = result.LastCheckOutUtc;
        WorkedMinutes = result.WorkedMinutes;
        LateMinutes = result.LateMinutes;
        EarlyLeaveMinutes = result.EarlyLeaveMinutes;
        MealOverMinutes = result.MealOverMinutes;
        MissingCheckOut = result.MissingCheckOut;
        Justification = result.Justification;
        CalculatedAtUtc = nowUtc;
    }
}

public sealed record AttendanceResult(
    AttendanceStatus Status,
    DateTimeOffset? FirstCheckInUtc,
    DateTimeOffset? LastCheckOutUtc,
    int WorkedMinutes,
    int LateMinutes,
    int EarlyLeaveMinutes,
    bool MissingCheckOut,
    DateTimeOffset? MealStartUtc = null,
    DateTimeOffset? MealEndUtc = null,
    int MealOverMinutes = 0,
    IncidenceType? Justification = null);
