using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Attendance;

public enum IncidenceType
{
    /// <summary>Olvido de checada: agrega el movimiento faltante (sin alterar los existentes).</summary>
    MissedPunch = 1,

    /// <summary>Permiso con o sin goce: justifica el día o el retardo.</summary>
    Permission = 2,

    Vacation = 3,

    /// <summary>Incapacidad (por ejemplo, del IMSS).</summary>
    SickLeave = 4,

    /// <summary>Justificante de falta o retardo.</summary>
    AbsenceJustification = 5,

    /// <summary>Autorización de tiempo extra: distingue las horas extra autorizadas de las no autorizadas.</summary>
    OvertimeAuthorization = 6,
}

public enum IncidenceStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Cancelled = 3,
}

public static class IncidenceTypeExtensions
{
    /// <summary>Tipos que cubren días completos (falta o retardo justificados).</summary>
    public static bool JustifiesDay(this IncidenceType type) =>
        type is IncidenceType.Permission or IncidenceType.Vacation or IncidenceType.SickLeave or IncidenceType.AbsenceJustification;
}

/// <summary>
/// Solicitud de incidencia. Los registros de acceso nunca se editan: cualquier corrección es una incidencia
/// con su motivo, quién la pidió, quién la aprobó y cuándo. Así el historial es íntegro y defendible.
/// </summary>
public sealed class Incidence : TenantEntity
{
    public const int MaxReasonLength = 500;
    public const int MaxRangeDays = 90;

    private Incidence() => Reason = string.Empty;

    public Guid EmployeeId { get; private set; }
    public IncidenceType Type { get; private set; }
    public DateOnly FromDate { get; private set; }
    public DateOnly ToDate { get; private set; }

    /// <summary>Olvido de checada: qué movimiento falta y a qué hora local ocurrió.</summary>
    public AccessKind? PunchKind { get; private set; }

    public TimeOnly? PunchTime { get; private set; }

    /// <summary>Autorización de tiempo extra: minutos autorizados por día.</summary>
    public int? Minutes { get; private set; }

    public string Reason { get; private set; }
    public IncidenceStatus Status { get; private set; }
    public Guid? RequestedByUserId { get; private set; }
    public DateTimeOffset RequestedAtUtc { get; private set; }
    public Guid? ReviewedByUserId { get; private set; }
    public string? ReviewedByName { get; private set; }
    public DateTimeOffset? ReviewedAtUtc { get; private set; }
    public string? ReviewComment { get; private set; }

    /// <summary>Movimiento creado al aprobar un olvido de checada.</summary>
    public Guid? CreatedAccessEventId { get; private set; }

    public static Result<Incidence> Create(
        Guid tenantId,
        Guid employeeId,
        IncidenceType type,
        DateOnly from,
        DateOnly to,
        string reason,
        Guid? requestedByUserId,
        DateTimeOffset nowUtc,
        DateOnly today,
        AccessKind? punchKind = null,
        TimeOnly? punchTime = null,
        int? minutes = null)
    {
        if (!Enum.IsDefined(type))
        {
            return new Error("incidence.invalid_type", "El tipo de incidencia no es válido.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return new Error("incidence.reason_required", "Escribe el motivo de la solicitud.");
        }

        if (reason.Trim().Length > MaxReasonLength)
        {
            return new Error("incidence.reason_too_long", $"El motivo admite hasta {MaxReasonLength} caracteres.");
        }

        if (to < from)
        {
            return new Error("incidence.invalid_range", "La fecha final no puede ser anterior a la inicial.");
        }

        if (to.DayNumber - from.DayNumber + 1 > MaxRangeDays)
        {
            return new Error("incidence.range_too_large", $"Una solicitud cubre como máximo {MaxRangeDays} días.");
        }

        switch (type)
        {
            case IncidenceType.MissedPunch:
                if (from != to)
                {
                    return new Error("incidence.single_day", "El olvido de checada es de un solo día.");
                }

                if (punchKind is not { } kind || !Enum.IsDefined(kind) || punchTime is null)
                {
                    return new Error("incidence.punch_required", "Indica qué movimiento olvidaste y a qué hora fue.");
                }

                if (from > today)
                {
                    return new Error("incidence.future_punch", "No se puede registrar un olvido de checada en una fecha futura.");
                }

                break;

            case IncidenceType.OvertimeAuthorization:
                if (minutes is not (> 0 and <= 12 * 60))
                {
                    return new Error("incidence.minutes_required", "Indica los minutos de tiempo extra autorizados por día (hasta 12 horas).");
                }

                break;

            default:
                if (punchKind is not null || punchTime is not null)
                {
                    return new Error("incidence.unexpected_punch", "Este tipo de incidencia no lleva movimiento ni hora.");
                }

                break;
        }

        return new Incidence
        {
            TenantId = tenantId,
            EmployeeId = employeeId,
            Type = type,
            FromDate = from,
            ToDate = to,
            PunchKind = type == IncidenceType.MissedPunch ? punchKind : null,
            PunchTime = type == IncidenceType.MissedPunch ? punchTime : null,
            Minutes = type == IncidenceType.OvertimeAuthorization ? minutes : null,
            Reason = reason.Trim(),
            Status = IncidenceStatus.Pending,
            RequestedByUserId = requestedByUserId,
            RequestedAtUtc = nowUtc,
        };
    }

    public bool Covers(DateOnly date) => date >= FromDate && date <= ToDate;

    public Result Approve(Guid? reviewerUserId, string reviewerName, string? comment, DateTimeOffset nowUtc) =>
        Review(IncidenceStatus.Approved, reviewerUserId, reviewerName, comment, nowUtc);

    public Result Reject(Guid? reviewerUserId, string reviewerName, string? comment, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(comment))
        {
            return new Error("incidence.comment_required", "Explica al empleado por qué se rechaza.");
        }

        return Review(IncidenceStatus.Rejected, reviewerUserId, reviewerName, comment, nowUtc);
    }

    /// <summary>Solo quien la pidió puede cancelarla, y solo mientras está pendiente.</summary>
    public Result Cancel(Guid? userId, DateTimeOffset nowUtc)
    {
        if (Status != IncidenceStatus.Pending)
        {
            return Error.Conflict("incidence.not_pending", "Solo se pueden cancelar solicitudes pendientes.");
        }

        if (userId is null || userId != RequestedByUserId)
        {
            return Error.Forbidden("incidence.not_owner", "Solo quien hizo la solicitud puede cancelarla.");
        }

        Status = IncidenceStatus.Cancelled;
        ReviewedAtUtc = nowUtc;
        return Result.Success();
    }

    public void LinkAccessEvent(Guid accessEventId) => CreatedAccessEventId = accessEventId;

    private Result Review(IncidenceStatus status, Guid? reviewerUserId, string reviewerName, string? comment, DateTimeOffset nowUtc)
    {
        if (Status != IncidenceStatus.Pending)
        {
            return Error.Conflict("incidence.not_pending", "La solicitud ya fue atendida.");
        }

        if (comment is { Length: > MaxReasonLength })
        {
            return new Error("incidence.comment_too_long", $"El comentario admite hasta {MaxReasonLength} caracteres.");
        }

        Status = status;
        ReviewedByUserId = reviewerUserId;
        ReviewedByName = reviewerName;
        ReviewedAtUtc = nowUtc;
        ReviewComment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        return Result.Success();
    }
}

/// <summary>Días de vacaciones según la Ley Federal del Trabajo (art. 76, vigente desde 2023).</summary>
public static class VacationLaw
{
    /// <summary>
    /// Días por año de servicio cumplido: 12 el primer año y 2 más por año hasta 20 (quinto año);
    /// desde el sexto, 2 más por cada 5 años (22 del 6.º al 10.º, 24 del 11.º al 15.º…).
    /// </summary>
    public static int DaysForServiceYear(int serviceYear)
    {
        if (serviceYear < 1)
        {
            return 0;
        }

        if (serviceYear <= 5)
        {
            return 10 + (2 * serviceYear);
        }

        return 20 + (2 * ((serviceYear - 1) / 5));
    }

    /// <summary>Años de servicio cumplidos a la fecha.</summary>
    public static int CompletedYears(DateOnly hiredOn, DateOnly date)
    {
        var years = date.Year - hiredOn.Year;
        if (date < hiredOn.AddYears(years))
        {
            years--;
        }

        return Math.Max(0, years);
    }
}
