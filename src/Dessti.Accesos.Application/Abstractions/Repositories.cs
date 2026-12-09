using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Compliance;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Tenants;

namespace Dessti.Accesos.Application.Abstractions;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct);
}

public interface ITenantRepository
{
    Task<Tenant?> GetAsync(Guid tenantId, CancellationToken ct);

    Task<TenantLogo?> GetLogoAsync(Guid tenantId, CancellationToken ct);
    void AddLogo(TenantLogo logo);
    void RemoveLogo(TenantLogo logo);
}

public interface IEmployeeRepository
{
    Task<Employee?> GetAsync(Guid id, CancellationToken ct);

    /// <summary>Carga en una sola consulta los empleados indicados (para reportes).</summary>
    Task<IReadOnlyList<Employee>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);

    Task<bool> NumberExistsAsync(string employeeNumber, CancellationToken ct);

    /// <summary>Empleados activos de la empresa (para el límite del plan).</summary>
    Task<int> CountActiveAsync(CancellationToken ct);

    /// <summary>Ids de empleados cuyo nombre, número o correo contiene el texto (búsqueda en el servidor, sin tope de 100).</summary>
    Task<IReadOnlyList<Guid>> SearchIdsAsync(string text, int limit, CancellationToken ct);
    Task<bool> EmailExistsAsync(string email, CancellationToken ct);
    /// <param name="onlyIds">Si se indica, limita el resultado a esos empleados (alcance de supervisor).</param>
    Task<PagedResult<Employee>> ListAsync(string? search, bool? active, int page, int pageSize, CancellationToken ct, IReadOnlySet<Guid>? onlyIds = null);

    /// <summary>Empleados de la empresa con alguno de esos números (para cargas masivas).</summary>
    Task<IReadOnlyList<Employee>> FindByNumbersAsync(IReadOnlyCollection<string> employeeNumbers, CancellationToken ct);

    /// <summary>Empleados que tienen como supervisor directo al indicado.</summary>
    Task<IReadOnlyList<Guid>> ListTeamIdsAsync(Guid managerId, CancellationToken ct);

    /// <summary>Empleados con política asignada que estaban contratados en la fecha dada.</summary>
    Task<IReadOnlyList<Guid>> ListIdsForClosingAsync(DateOnly date, CancellationToken ct);

    void Add(Employee employee);

    Task<EmployeePhoto?> GetPhotoAsync(Guid employeeId, CancellationToken ct);
    void AddPhoto(EmployeePhoto photo);
    void RemovePhoto(EmployeePhoto photo);
}

public interface IWorkSiteRepository
{
    Task<WorkSite?> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<WorkSite>> ListAsync(CancellationToken ct);
    void Add(WorkSite site);
}

public interface IDeviceRepository
{
    Task<EmployeeDevice?> FindAsync(Guid employeeId, string fingerprint, CancellationToken ct);
    Task<IReadOnlyList<EmployeeDevice>> ListAsync(IReadOnlySet<Guid>? employeeIds, CancellationToken ct);

    /// <summary>Equipos por id (para etiquetar movimientos del historial).</summary>
    Task<IReadOnlyList<EmployeeDevice>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
    void Add(EmployeeDevice device);

    void AddAttempt(AccessAttempt attempt);

    /// <summary>Intentos rechazados por empleado y día local, para el reporte.</summary>
    Task<IReadOnlyList<AccessAttempt>> ListAttemptsAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, IReadOnlySet<Guid>? employeeIds, CancellationToken ct);
}

/// <summary>
/// Movimiento del historial de accesos: un registro aceptado (access_events) o un intento rechazado (access_attempts).
/// </summary>
public sealed record AccessMovementRow(
    Guid Id,
    Guid EmployeeId,
    AccessKind Kind,
    DateTimeOffset OccurredAtUtc,
    bool Rejected,
    AccessSource? Source,
    bool? WithinGeofence,
    double? Latitude,
    double? Longitude,
    AccessRejection? Reason,
    int? DistanceMeters,
    Guid? DeviceId,
    string? IpAddress,
    bool? SelfService,
    double? AccuracyMeters = null,
    ZoneSnapshot? Zone = null);

/// <param name="EmployeeIds">Null: todos los empleados visibles por la RLS (administrador).</param>
/// <param name="Rejected">Null: ambos; true: solo rechazados; false: solo aceptados.</param>
public sealed record AccessMovementFilter(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    IReadOnlySet<Guid>? EmployeeIds,
    AccessKind? Kind,
    bool? Rejected);

public sealed record AccessMovementCounts(int Accepted, int Rejected, int OutsideGeofence, int Web, int Mobile, int Imported);

/// <summary>
/// Hoja de accesos: una fila por empleado y día (calendario de la empresa) con la primera entrada, la comida y la
/// última salida aceptadas, y cuántos movimientos tuvo, cuántos se rechazaron y cuántos fueron fuera de zona.
/// </summary>
public sealed record AccessSheetRow(
    Guid EmployeeId,
    string EmployeeNumber,
    string FullName,
    string? Department,
    DateOnly LocalDate,
    DateTimeOffset? CheckInUtc,
    DateTimeOffset? MealStartUtc,
    DateTimeOffset? MealEndUtc,
    DateTimeOffset? CheckOutUtc,
    int Accepted,
    int Rejected,
    int OutsideGeofence);

public interface IAccessEventRepository
{
    /// <summary>Historial combinado (aceptados + rechazados), del más reciente al más antiguo, paginado en la base.</summary>
    Task<PagedResult<AccessMovementRow>> ListMovementsAsync(AccessMovementFilter filter, int page, int pageSize, CancellationToken ct);

    /// <summary>Totales del historial con el mismo filtro (sin paginar).</summary>
    Task<AccessMovementCounts> CountMovementsAsync(AccessMovementFilter filter, CancellationToken ct);

    /// <summary>
    /// Hoja por persona y día, agrupada y paginada en la base (del día más reciente al más antiguo, luego por nombre).
    /// <paramref name="onlyIssues"/>: solo filas con intentos rechazados o registros fuera de zona.
    /// </summary>
    Task<PagedResult<AccessSheetRow>> ListSheetAsync(AccessMovementFilter filter, string timeZoneId, bool onlyIssues, int page, int pageSize, CancellationToken ct);

    /// <summary>Tipo del último acceso del empleado dentro del intervalo [startUtc, endUtc).</summary>
    Task<AccessKind?> LastKindAsync(Guid employeeId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct);

    Task<IReadOnlyList<AccessEvent>> ListAsync(Guid employeeId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct);

    void Add(AccessEvent accessEvent);
}

public sealed record IncidenceFilter(
    IReadOnlySet<Guid>? EmployeeIds,
    IncidenceStatus? Status,
    IncidenceType? Type,
    DateOnly? From,
    DateOnly? To);

public interface IIncidenceRepository
{
    Task<Incidence?> GetAsync(Guid id, CancellationToken ct);
    Task<PagedResult<Incidence>> ListAsync(IncidenceFilter filter, int page, int pageSize, CancellationToken ct);

    /// <summary>Incidencias aprobadas que cubren alguna fecha del rango (para cálculo y cumplimiento).</summary>
    Task<IReadOnlyList<Incidence>> ListApprovedAsync(IReadOnlySet<Guid>? employeeIds, DateOnly from, DateOnly to, CancellationToken ct);

    /// <summary>Solicitudes que se traslapan con el rango, pendientes o aprobadas (para evitar duplicados).</summary>
    Task<IReadOnlyList<Incidence>> ListOpenOverlappingAsync(Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct);

    Task<int> CountPendingAsync(IReadOnlySet<Guid>? employeeIds, Guid? excludeEmployeeId, CancellationToken ct);
    void Add(Incidence incidence);
}

public interface IShiftRepository
{
    Task<ShiftAssignment?> GetAsync(Guid employeeId, DateOnly date, CancellationToken ct);
    Task<IReadOnlyList<ShiftAssignment>> ListAsync(IReadOnlySet<Guid>? employeeIds, DateOnly from, DateOnly to, CancellationToken ct);
    void Add(ShiftAssignment assignment);
    void Remove(ShiftAssignment assignment);

    /// <summary>Reglas permanentes cuya vigencia se cruza con el rango (con seguimiento: pueden modificarse al guardar).</summary>
    Task<IReadOnlyList<ShiftRule>> ListRulesAsync(IReadOnlySet<Guid>? employeeIds, DateOnly from, DateOnly to, CancellationToken ct);

    void AddRule(ShiftRule rule);
    void RemoveRule(ShiftRule rule);
}

public interface IKioskRepository
{
    Task<Kiosk?> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<Kiosk>> ListAsync(CancellationToken ct);
    void Add(Kiosk kiosk);

    /// <summary>Registros recientes hechos en el kiosco (para la confirmación en pantalla).</summary>
    Task<IReadOnlyList<AccessEvent>> RecentEventsAsync(Guid kioskId, DateTimeOffset sinceUtc, CancellationToken ct);
}

public interface IIntegrityRepository
{
    Task<IntegritySeal?> LastSealAsync(CancellationToken ct);
    Task<IReadOnlyList<IntegritySeal>> ListSealsAsync(DateOnly from, DateOnly to, CancellationToken ct);

    /// <summary>Sello anterior a la fecha (para verificar la continuidad de la cadena).</summary>
    Task<IntegritySeal?> SealBeforeAsync(DateOnly date, CancellationToken ct);

    void AddSeal(IntegritySeal seal);

    /// <summary>Todos los registros de la empresa en el intervalo [startUtc, endUtc).</summary>
    Task<IReadOnlyList<AccessEvent>> ListEventsAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct);

    /// <summary>Fecha del primer registro de la empresa (inicio de la cadena de sellos).</summary>
    Task<DateTimeOffset?> FirstEventAtAsync(CancellationToken ct);
}

public interface IReminderRepository
{
    Task<bool> WasSentAsync(Guid employeeId, DateOnly date, ReminderKind kind, CancellationToken ct);
    void Add(ReminderLog log);
}

public sealed record AuditEntryRow(
    Guid Id,
    DateTimeOffset OccurredAtUtc,
    Guid? UserId,
    string Action,
    string EntityName,
    string EntityId,
    string? Details,
    string? IpAddress);

public interface IAuditRepository
{
    Task<PagedResult<AuditEntryRow>> ListAsync(string? entity, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, int page, int pageSize, CancellationToken ct);
}

public interface IAttendanceRepository
{
    Task<AttendancePolicy?> GetPolicyAsync(Guid policyId, CancellationToken ct);
    Task<IReadOnlyList<AttendancePolicy>> ListPoliciesAsync(CancellationToken ct);
    void AddPolicy(AttendancePolicy policy);

    Task<bool> IsHolidayAsync(DateOnly date, CancellationToken ct);
    Task<Holiday?> GetHolidayAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<Holiday>> ListHolidaysAsync(int year, CancellationToken ct);
    Task<bool> HolidayExistsAsync(DateOnly date, CancellationToken ct);
    void AddHoliday(Holiday holiday);

    Task<AttendanceDay?> GetDayAsync(Guid employeeId, DateOnly date, CancellationToken ct);
    /// <param name="onlyEmployees">Si se indica (y no hay empleado concreto), limita a esos empleados.</param>
    Task<IReadOnlyList<AttendanceDay>> ListDaysAsync(Guid? employeeId, DateOnly from, DateOnly to, CancellationToken ct, IReadOnlySet<Guid>? onlyEmployees = null);
    void AddDay(AttendanceDay day);
}
