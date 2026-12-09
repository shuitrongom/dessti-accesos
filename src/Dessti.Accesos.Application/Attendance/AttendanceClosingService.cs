using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Services;

namespace Dessti.Accesos.Application.Attendance;

/// <summary>
/// Cierre diario de asistencia. Genera el resultado de los días ya terminados para todos los empleados
/// con política: así se registran las faltas de quien nunca checó y se marcan las salidas faltantes.
/// Es idempotente: un día cerrado no se vuelve a procesar.
/// </summary>
public sealed class AttendanceClosingService(
    ITenantRepository tenants,
    IEmployeeRepository employees,
    IAttendanceRepository attendance,
    AttendanceService attendanceService,
    ScheduleResolver schedules,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>Días hacia atrás que se revisan, para recuperarse si el proceso estuvo detenido.</summary>
    public const int CatchUpDays = 3;

    public async Task<int> CloseRecentDaysAsync(Guid tenantId, CancellationToken ct)
    {
        var tenant = await tenants.GetAsync(tenantId, ct);
        if (tenant is null || !tenant.IsActive)
        {
            return 0;
        }

        var tz = TimeZoneInfo.FindSystemTimeZoneById(tenant.TimeZoneId);
        var today = LocalDay.Of(clock.GetUtcNow(), tz);

        var processed = 0;
        for (var offset = CatchUpDays; offset >= 1; offset--)
        {
            processed += await CloseDayAsync(tenantId, today.AddDays(-offset), tz, ct);
        }

        return processed;
    }

    private async Task<int> CloseDayAsync(Guid tenantId, DateOnly date, TimeZoneInfo tz, CancellationToken ct)
    {
        var ids = await employees.ListIdsForClosingAsync(date, ct);
        var now = clock.GetUtcNow();

        var processed = 0;
        foreach (var employeeId in ids)
        {
            if (await employees.GetAsync(employeeId, ct) is not { } employee)
            {
                continue;
            }

            // Fin real del día laboral del empleado (un turno nocturno se extiende hasta el mediodía siguiente).
            var (_, dayEndUtc) = await schedules.BoundsAsync(employee, date, tz, ct);
            if (now < dayEndUtc)
            {
                continue;
            }

            // Se recalcula si no existe o si se calculó antes de que terminara el día (por ejemplo, al checar la entrada).
            var day = await attendance.GetDayAsync(employeeId, date, ct);
            if (day is not null && day.Status != AttendanceStatus.Pending && day.CalculatedAtUtc >= dayEndUtc)
            {
                continue;
            }

            var result = await attendanceService.RecalculateAsync(tenantId, employeeId, date, ct);
            if (result.IsSuccess)
            {
                processed++;
            }
        }

        if (processed > 0)
        {
            await unitOfWork.SaveChangesAsync(ct);
        }

        return processed;
    }
}
