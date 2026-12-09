using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Application.Reporting;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Services;

namespace Dessti.Accesos.Application.Access;

/// <summary>Una fila de la carga masiva de entradas y salidas: un empleado en un día, con sus cuatro movimientos.</summary>
/// <param name="ParseError">Si la celda no se pudo leer (fecha u hora inválida), el mensaje para el log.</param>
public sealed record AccessImportRow(
    int RowNumber,
    string EmployeeNumber,
    DateOnly? Date,
    TimeOnly? CheckIn,
    TimeOnly? MealStart,
    TimeOnly? MealEnd,
    TimeOnly? CheckOut,
    string? ParseError = null);

public interface IAccessImportReader
{
    Result<IReadOnlyList<AccessImportRow>> Read(Stream file);
}

public sealed record ImportedDayDto(int RowNumber, string EmployeeNumber, string EmployeeName, DateOnly Date, int Movements);

/// <param name="Stored">Días guardados (vacío si hubo errores: la carga es todo o nada).</param>
public sealed record AccessImportResultDto(int RowsRead, int MovementsStored, IReadOnlyList<ImportedDayDto> Stored, IReadOnlyList<Employees.ImportRowError> Errors);

/// <summary>
/// Carga masiva de entradas y salidas desde Excel (por ejemplo, de un reloj checador anterior o de días capturados en papel).
/// Valida todo el archivo antes de guardar: si alguna fila tiene error no se guarda nada y se informa cada fila.
/// Las horas se interpretan en la zona horaria de la empresa; cada día se recalcula con su política.
/// </summary>
public sealed class ImportAccessesHandler(
    IAccessImportReader reader,
    IEmployeeRepository employees,
    IAccessEventRepository accessEvents,
    ITenantRepository tenants,
    AttendanceService attendanceService,
    ScheduleResolver schedules,
    IReportGenerator reports,
    TeamScope scope,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    private const int MaxRows = 5000;

    public ReportFile Template() => reports.AccessImportTemplate();

    public async Task<Result<AccessImportResultDto>> HandleAsync(Stream file, CancellationToken ct)
    {
        var parsed = reader.Read(file);
        if (parsed.IsFailure)
        {
            return parsed.Error!;
        }

        var rows = parsed.Value;
        if (rows.Count == 0)
        {
            return new Error("import.empty", "El archivo no tiene filas para importar.");
        }

        if (rows.Count > MaxRows)
        {
            return new Error("import.too_many", $"El archivo tiene {rows.Count} filas; el máximo por carga es {MaxRows}.");
        }

        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        if (tenant is null)
        {
            return Error.NotFound("tenant.not_found", "La empresa no existe.");
        }

        var tz = TimeZoneInfo.FindSystemTimeZoneById(tenant.TimeZoneId);
        var now = clock.GetUtcNow();
        var today = LocalDay.Of(now, tz);
        var visible = await scope.VisibleEmployeeIdsAsync(ct);
        var people = (await employees.FindByNumbersAsync(rows.Select(r => r.EmployeeNumber.Trim()).Distinct().ToList(), ct))
            .ToDictionary(e => e.EmployeeNumber, StringComparer.OrdinalIgnoreCase);

        var errors = new List<Employees.ImportRowError>();
        var seen = new HashSet<(Guid, DateOnly)>();
        var planned = new List<(AccessImportRow Row, Domain.Employees.Employee Employee, DateOnly Date, List<(AccessKind Kind, DateTimeOffset At)> Punches)>();

        foreach (var row in rows)
        {
            void Fail(string message) => errors.Add(new Employees.ImportRowError(row.RowNumber, message));

            if (row.ParseError is { } parseError)
            {
                Fail(parseError);
                continue;
            }

            if (!people.TryGetValue(row.EmployeeNumber.Trim(), out var employee) || (visible is not null && !visible.Contains(employee.Id)))
            {
                Fail($"No existe un empleado con el número '{row.EmployeeNumber}'.");
                continue;
            }

            if (row.Date is not { } date)
            {
                Fail("Falta la fecha.");
                continue;
            }

            if (date > today)
            {
                Fail($"La fecha {date:dd/MM/yyyy} es futura.");
                continue;
            }

            if (date < employee.HiredOn || (employee.TerminatedOn is { } end && date > end))
            {
                Fail($"{employee.FullName} no estaba contratado el {date:dd/MM/yyyy}.");
                continue;
            }

            if (row.CheckIn is null)
            {
                Fail("Falta la hora de entrada.");
                continue;
            }

            if ((row.MealStart is null) != (row.MealEnd is null))
            {
                Fail("La salida y el regreso de comer van juntos: captura ambos o ninguno.");
                continue;
            }

            // Las horas deben ir en orden: entrada < salida a comer < regreso < salida.
            var sequence = new (AccessKind Kind, TimeOnly? Time)[]
            {
                (AccessKind.CheckIn, row.CheckIn),
                (AccessKind.MealStart, row.MealStart),
                (AccessKind.MealEnd, row.MealEnd),
                (AccessKind.CheckOut, row.CheckOut),
            }.Where(p => p.Time is not null).ToList();

            // En turno nocturno las horas cruzan la medianoche una vez (22:00 → 06:00 del día siguiente).
            var overnight = (await schedules.ForAsync(employee, date, ct)).IsOvernight;
            var locals = new List<(AccessKind Kind, DateTime Local)>();
            var dayOffset = 0;
            var outOfOrder = false;
            foreach (var (kind, time) in sequence)
            {
                var local = date.AddDays(dayOffset).ToDateTime(time!.Value);
                if (locals.Count > 0 && local <= locals[^1].Local)
                {
                    if (overnight && dayOffset == 0)
                    {
                        dayOffset = 1;
                        local = local.AddDays(1);
                    }

                    if (local <= locals[^1].Local)
                    {
                        outOfOrder = true;
                        break;
                    }
                }

                locals.Add((kind, local));
            }

            if (outOfOrder)
            {
                Fail(overnight
                    ? "Las horas no van en orden (entrada, salida a comer, regreso y salida; en turno nocturno pueden cruzar la medianoche una vez)."
                    : "Las horas no van en orden (entrada, salida a comer, regreso y salida).");
                continue;
            }

            if (!seen.Add((employee.Id, date)))
            {
                Fail($"{employee.FullName} aparece dos veces el {date:dd/MM/yyyy}.");
                continue;
            }

            var (startUtc, endUtc) = await schedules.BoundsAsync(employee, date, tz, ct);
            if ((await accessEvents.ListAsync(employee.Id, startUtc, endUtc, ct)).Count > 0)
            {
                Fail($"{employee.FullName} ya tiene registros el {date:dd/MM/yyyy}; no se sobrescriben.");
                continue;
            }

            if (locals.Any(p => tz.IsInvalidTime(DateTime.SpecifyKind(p.Local, DateTimeKind.Unspecified))))
            {
                Fail("Hay una hora que no existe ese día por el cambio de horario.");
                continue;
            }

            var punches = locals.Select(p => (p.Kind, At: ToUtc(p.Local, tz))).ToList();
            if (punches.Any(p => p.At < startUtc || p.At >= endUtc))
            {
                Fail("Hay horas fuera del día laboral de ese empleado.");
                continue;
            }
            if (punches.Any(p => p.At > now))
            {
                Fail("Hay horas que todavía no ocurren.");
                continue;
            }

            planned.Add((row, employee, date, punches));
        }

        // Todo o nada: con un solo error no se guarda ninguna fila.
        if (errors.Count > 0)
        {
            return new AccessImportResultDto(rows.Count, 0, [], errors.OrderBy(e => e.RowNumber).ToList());
        }

        foreach (var (_, employee, _, punches) in planned)
        {
            foreach (var (kind, at) in punches)
            {
                accessEvents.Add(AccessEvent.Create(currentUser.TenantId, employee.Id, kind, at, now, AccessSource.Import, selfService: false));
            }
        }

        await unitOfWork.SaveChangesAsync(ct);

        // Con los movimientos ya guardados se recalcula cada día (puntualidad, retardo, comida, horas).
        foreach (var (_, employee, date, _) in planned)
        {
            var recalculated = await attendanceService.RecalculateAsync(currentUser.TenantId, employee.Id, date, ct);
            if (recalculated.IsFailure)
            {
                return recalculated.Error!;
            }
        }

        await unitOfWork.SaveChangesAsync(ct);

        return new AccessImportResultDto(
            rows.Count,
            planned.Sum(p => p.Punches.Count),
            planned.Select(p => new ImportedDayDto(p.Row.RowNumber, p.Employee.EmployeeNumber, p.Employee.FullName, p.Date, p.Punches.Count)).ToList(),
            []);
    }

    private static DateTimeOffset ToUtc(DateTime local, TimeZoneInfo tz) =>
        new(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), tz), TimeSpan.Zero);
}
