using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Services;

namespace Dessti.Accesos.Application.Access;

public enum MovementOutcome
{
    Accepted,
    Rejected,
}

/// <summary>Un movimiento del historial de accesos, con su contexto (origen, equipo, ubicación y motivo de rechazo).</summary>
/// <param name="LocalDate">Día en la zona horaria de la empresa.</param>
/// <param name="Device">Equipo legible ("Chrome en Windows"); solo en aceptados registrados desde un equipo conocido.</param>
public sealed record AccessMovementDto(
    Guid Id,
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    AccessKind Kind,
    DateTimeOffset OccurredAtUtc,
    DateOnly LocalDate,
    MovementOutcome Outcome,
    AccessSource? Source,
    bool? WithinGeofence,
    double? Latitude,
    double? Longitude,
    AccessRejection? RejectionReason,
    int? DistanceMeters,
    DeviceKind? DeviceKind,
    string? Device,
    string? IpAddress,
    bool? SelfService,
    double? AccuracyMeters = null,
    ZoneSnapshot? Zone = null);

public sealed record AccessHistorySummaryDto(int Total, int Accepted, int Rejected, int OutsideGeofence, int Web, int Mobile, int Imported);

public sealed record AccessHistoryDto(
    IReadOnlyList<AccessMovementDto> Items,
    int Total,
    int Page,
    int PageSize,
    AccessHistorySummaryDto Summary,
    string TimeZoneId);

/// <param name="Search">Texto libre: nombre, número o correo del empleado (se busca en el servidor).</param>
/// <param name="OnlyIssues">Solo en la hoja: filas con intentos rechazados o registros fuera de zona.</param>
public sealed record AccessHistoryQuery(
    Guid? EmployeeId,
    DateOnly From,
    DateOnly To,
    AccessKind? Kind = null,
    MovementOutcome? Outcome = null,
    int Page = 1,
    int PageSize = 50,
    string? Search = null,
    bool OnlyIssues = false);

/// <summary>Fila de la hoja por persona y día, lista para mostrar.</summary>
public sealed record AccessSheetRowDto(
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    string? Department,
    DateOnly LocalDate,
    DateTimeOffset? CheckInUtc,
    DateTimeOffset? MealStartUtc,
    DateTimeOffset? MealEndUtc,
    DateTimeOffset? CheckOutUtc,
    int Accepted,
    int Rejected,
    int OutsideGeofence,
    int? WorkedMinutes);

public sealed record AccessSheetDto(IReadOnlyList<AccessSheetRowDto> Items, int Total, int Page, int PageSize, string TimeZoneId);

/// <summary>
/// Historial de accesos (bitácora): registros aceptados e intentos rechazados, combinados y paginados en la base.
/// Alcance: el administrador ve toda la empresa, el supervisor a su equipo y el empleado solo a sí mismo.
/// </summary>
public sealed class AccessHistoryHandler(
    IAccessEventRepository accessEvents,
    IDeviceRepository devices,
    IEmployeeRepository employees,
    ITenantRepository tenants,
    ICurrentUser currentUser,
    Employees.TeamScope scope,
    TimeProvider clock)
{
    public const int MaxPageSize = 100;

    /// <summary>La consulta está paginada en la base, así que admite el historial completo (hasta 10 años).</summary>
    public const int MaxRangeDays = 3660;

    /// <summary>Tope de filas exportables a Excel en un solo archivo.</summary>
    public const int MaxExportRows = 20_000;

    private const int MaxSearchLength = 100;
    private const int MaxSearchMatches = 2_000;

    public async Task<Result<AccessHistoryDto>> HandleAsync(AccessHistoryQuery query, CancellationToken ct)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);

        var context = await ResolveAsync(query, ct);
        if (context.IsFailure)
        {
            return context.Error!;
        }

        var (filter, tz, _) = context.Value;
        var rows = await accessEvents.ListMovementsAsync(filter, page, pageSize, ct);
        var counts = await accessEvents.CountMovementsAsync(filter, ct);
        var items = await DescribeAsync(rows.Items, tz, ct);

        return new AccessHistoryDto(
            items,
            rows.Total,
            page,
            pageSize,
            new AccessHistorySummaryDto(
                counts.Accepted + counts.Rejected,
                counts.Accepted,
                counts.Rejected,
                counts.OutsideGeofence,
                counts.Web,
                counts.Mobile,
                counts.Imported),
            tz.Id);
    }

    /// <summary>
    /// Hoja por persona y día: con 200 empleados son 200 filas por día en lugar de 800 movimientos sueltos.
    /// Mismo alcance que la bitácora (administrador, supervisor, empleado).
    /// </summary>
    public async Task<Result<AccessSheetDto>> SheetAsync(AccessHistoryQuery query, CancellationToken ct)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);

        var context = await ResolveAsync(query, ct);
        if (context.IsFailure)
        {
            return context.Error!;
        }

        var (filter, tz, _) = context.Value;
        var rows = await accessEvents.ListSheetAsync(filter, tz.Id, query.OnlyIssues, page, pageSize, ct);
        var items = rows.Items
            .Select(r => new AccessSheetRowDto(
                r.EmployeeId,
                r.EmployeeNumber,
                r.FullName,
                r.Department,
                r.LocalDate,
                r.CheckInUtc,
                r.MealStartUtc,
                r.MealEndUtc,
                r.CheckOutUtc,
                r.Accepted,
                r.Rejected,
                r.OutsideGeofence,
                WorkedMinutes(r)))
            .ToList();
        return new AccessSheetDto(items, rows.Total, page, pageSize, tz.Id);
    }

    /// <summary>Tiempo en el día (entrada a salida menos la comida). Solo si ambos extremos existen y son coherentes.</summary>
    private static int? WorkedMinutes(AccessSheetRow r)
    {
        if (r.CheckInUtc is not { } start || r.CheckOutUtc is not { } end || end <= start)
        {
            return null;
        }

        var total = end - start;
        if (r.MealStartUtc is { } mealStart && r.MealEndUtc is { } mealEnd && mealEnd > mealStart && mealStart >= start && mealEnd <= end)
        {
            total -= mealEnd - mealStart;
        }

        return (int)Math.Round(total.TotalMinutes);
    }

    /// <summary>Todos los movimientos del filtro (sin paginar) con el contexto de la empresa, para exportar a Excel.</summary>
    public async Task<Result<Reporting.AccessHistoryReportData>> BuildExportAsync(AccessHistoryQuery query, CancellationToken ct)
    {
        var context = await ResolveAsync(query, ct);
        if (context.IsFailure)
        {
            return context.Error!;
        }

        var (filter, tz, employeeId) = context.Value;
        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        if (tenant is null)
        {
            return Error.NotFound("tenant.not_found", "La empresa no existe.");
        }

        var rows = await accessEvents.ListMovementsAsync(filter, 1, MaxExportRows + 1, ct);
        if (rows.Total > MaxExportRows)
        {
            return new Error(
                "history.too_many_rows",
                $"El periodo tiene {rows.Total:N0} movimientos; el máximo por archivo es {MaxExportRows:N0}. Acota el rango o elige un empleado.");
        }

        var items = await DescribeAsync(rows.Items, tz, ct);
        var counts = await accessEvents.CountMovementsAsync(filter, ct);

        var me = currentUser.EmployeeId is { } myId ? await employees.GetAsync(myId, ct) : null;
        string? scopeLabel = null;
        if (employeeId is { } single)
        {
            var person = single == me?.Id ? me : await employees.GetAsync(single, ct);
            scopeLabel = person is null ? null : $"{person.FullName} · {person.EmployeeNumber}";
        }

        return new Reporting.AccessHistoryReportData(
            new Reporting.ReportBranding(tenant.Name, tenant.PrimaryColor, tenant.AccentColor),
            tz,
            query.From,
            query.To,
            clock.GetUtcNow(),
            me?.FullName ?? "Administración",
            scopeLabel,
            items,
            new AccessHistorySummaryDto(
                counts.Accepted + counts.Rejected,
                counts.Accepted,
                counts.Rejected,
                counts.OutsideGeofence,
                counts.Web,
                counts.Mobile,
                counts.Imported));
    }

    private async Task<Result<(AccessMovementFilter Filter, TimeZoneInfo Tz, Guid? EmployeeId)>> ResolveAsync(
        AccessHistoryQuery query,
        CancellationToken ct)
    {
        if (query.To < query.From)
        {
            return new Error("history.invalid_range", "La fecha final no puede ser anterior a la inicial.");
        }

        if (query.To.DayNumber - query.From.DayNumber > MaxRangeDays)
        {
            return new Error("history.range_too_large", "El rango máximo es de 10 años.");
        }

        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        if (tenant is null)
        {
            return Error.NotFound("tenant.not_found", "La empresa no existe.");
        }

        // Administrador: toda la empresa. Supervisor: su equipo. Empleado: solo él.
        var employeeId = query.EmployeeId;
        var visible = await scope.VisibleEmployeeIdsAsync(ct);
        if (visible is not null)
        {
            if (employeeId is { } requested)
            {
                if (!visible.Contains(requested))
                {
                    return Error.Forbidden("history.not_allowed", "No tienes acceso a los accesos de ese empleado.");
                }
            }
            else if (!scope.IsSupervisorOnly)
            {
                if (currentUser.EmployeeId is null)
                {
                    return Error.Forbidden("history.not_allowed", "Tu usuario no está asociado a un empleado.");
                }

                employeeId = currentUser.EmployeeId;
            }
        }

        var tz = TimeZoneInfo.FindSystemTimeZoneById(tenant.TimeZoneId);
        var (fromUtc, _) = LocalDay.BoundsUtc(query.From, tz);
        var (_, toUtc) = LocalDay.BoundsUtc(query.To, tz);
        IReadOnlySet<Guid>? who = employeeId is { } single ? new HashSet<Guid> { single } : visible;

        // Búsqueda libre: se resuelve en el servidor y se cruza con el alcance (nunca lo amplía).
        if (employeeId is null && query.Search is { } text && text.Trim().Length > 0)
        {
            var found = await employees.SearchIdsAsync(text.Trim()[..Math.Min(text.Trim().Length, MaxSearchLength)], MaxSearchMatches, ct);
            who = who is null ? found.ToHashSet() : found.Where(who.Contains).ToHashSet();
        }

        var filter = new AccessMovementFilter(
            fromUtc,
            toUtc,
            who,
            query.Kind,
            query.Outcome switch
            {
                MovementOutcome.Accepted => false,
                MovementOutcome.Rejected => true,
                _ => null,
            });

        return (filter, tz, employeeId);
    }

    private async Task<IReadOnlyList<AccessMovementDto>> DescribeAsync(IReadOnlyList<AccessMovementRow> rows, TimeZoneInfo tz, CancellationToken ct)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var people = (await employees.GetManyAsync(rows.Select(r => r.EmployeeId).ToHashSet(), ct)).ToDictionary(e => e.Id);
        var deviceIds = rows.Where(r => r.DeviceId is not null).Select(r => r.DeviceId!.Value).ToHashSet();
        var equipment = deviceIds.Count == 0
            ? new Dictionary<Guid, EmployeeDevice>()
            : (await devices.GetManyAsync(deviceIds, ct)).ToDictionary(d => d.Id);

        return rows
            .Select(r =>
            {
                var person = people.GetValueOrDefault(r.EmployeeId);
                var device = r.DeviceId is { } id ? equipment.GetValueOrDefault(id) : null;
                // Los registros aceptados no guardan distancia: se calcula contra la zona que aplicaba en ese momento.
                var distance = r.DistanceMeters
                    ?? (r.Zone is { } zone && r.Latitude is { } lat && r.Longitude is { } lon
                        ? (int)Math.Round(Domain.Services.GeoMath.DistanceMeters(zone.Latitude, zone.Longitude, lat, lon))
                        : null);
                return new AccessMovementDto(
                    r.Id,
                    r.EmployeeId,
                    person?.EmployeeNumber ?? "—",
                    person?.FullName ?? "Empleado",
                    r.Kind,
                    r.OccurredAtUtc,
                    LocalDay.Of(r.OccurredAtUtc, tz),
                    r.Rejected ? MovementOutcome.Rejected : MovementOutcome.Accepted,
                    r.Source,
                    r.WithinGeofence,
                    r.Latitude,
                    r.Longitude,
                    r.Reason,
                    distance,
                    device?.Kind,
                    device is null ? null : DescribeDevice(device),
                    r.IpAddress,
                    r.Rejected ? true : r.SelfService,
                    r.AccuracyMeters,
                    r.Zone);
            })
            .ToList();
    }

    private static string DescribeDevice(EmployeeDevice device)
    {
        var where = device.Model is { Length: > 0 } model ? model : device.Platform;
        return $"{device.Browser} en {where}";
    }
}
