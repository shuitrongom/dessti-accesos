using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Application.Employees;

/// <summary>Límite de empleados activos del plan contratado. Se revisa en cada alta, reactivación y carga masiva.</summary>
internal static class PlanLimit
{
    public static async Task<Error?> CheckAsync(ITenantRepository tenants, IEmployeeRepository employees, Guid tenantId, int adding, CancellationToken ct)
    {
        var tenant = await tenants.GetAsync(tenantId, ct);
        if (tenant?.EmployeeLimit is null)
        {
            return null;
        }

        var allowed = tenant.CanAddEmployees(await employees.CountActiveAsync(ct), adding);
        return allowed.IsFailure ? allowed.Error : null;
    }
}
