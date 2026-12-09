using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Attendance;

/// <summary>
/// Rol de turnos: para una fecha concreta, el empleado trabaja con otra política (por ejemplo, la semana de
/// turno nocturno) o descansa. Tiene prioridad sobre la política asignada al empleado.
/// </summary>
public sealed class ShiftAssignment : TenantEntity
{
    public const int MaxNoteLength = 200;

    private ShiftAssignment()
    {
    }

    public Guid EmployeeId { get; private set; }
    public DateOnly Date { get; private set; }

    /// <summary>Política del día; null = descanso.</summary>
    public Guid? PolicyId { get; private set; }

    public string? Note { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public bool IsRestDay => PolicyId is null;

    public static Result<ShiftAssignment> Create(Guid tenantId, Guid employeeId, DateOnly date, Guid? policyId, string? note, DateTimeOffset nowUtc)
    {
        if (note is { Length: > MaxNoteLength })
        {
            return new Error("shift.note_too_long", $"La nota admite hasta {MaxNoteLength} caracteres.");
        }

        return new ShiftAssignment
        {
            TenantId = tenantId,
            EmployeeId = employeeId,
            Date = date,
            PolicyId = policyId,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            UpdatedAtUtc = nowUtc,
        };
    }

    public void Change(Guid? policyId, string? note, DateTimeOffset nowUtc)
    {
        PolicyId = policyId;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(note.Trim().Length, MaxNoteLength)];
        UpdatedAtUtc = nowUtc;
    }
}
