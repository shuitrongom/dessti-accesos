using Dessti.Accesos.Application.Abstractions;

namespace Dessti.Accesos.Application.Employees;

/// <summary>
/// Alcance de visibilidad sobre el personal. Punto único que deciden todos los casos de uso:
///   • Administrador: toda la empresa.
///   • Supervisor: su equipo directo (empleados que lo tienen como supervisor) y él mismo.
///   • Empleado: solo él mismo.
/// </summary>
public sealed class TeamScope(IEmployeeRepository employees, ICurrentUser currentUser)
{
    private IReadOnlySet<Guid>? _cached;

    public bool IsAdmin => currentUser.IsInRole(Roles.Admin);

    public bool IsSupervisorOnly => !IsAdmin && currentUser.IsInRole(Roles.Supervisor);

    /// <summary>Empleados visibles; null significa "todos" (administrador).</summary>
    public async Task<IReadOnlySet<Guid>?> VisibleEmployeeIdsAsync(CancellationToken ct)
    {
        if (IsAdmin)
        {
            return null;
        }

        if (_cached is not null)
        {
            return _cached;
        }

        var visible = new HashSet<Guid>();
        if (currentUser.EmployeeId is { } me)
        {
            visible.Add(me);
            if (IsSupervisorOnly)
            {
                visible.UnionWith(await employees.ListTeamIdsAsync(me, ct));
            }
        }

        _cached = visible;
        return visible;
    }

    public async Task<bool> CanSeeAsync(Guid employeeId, CancellationToken ct) =>
        await VisibleEmployeeIdsAsync(ct) is not { } visible || visible.Contains(employeeId);
}
