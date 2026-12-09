using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Common;
using FluentValidation;

namespace Dessti.Accesos.Application.Access;

/// <param name="AccuracyMeters">Precisión del GPS reportada por el equipo.</param>
/// <param name="KioskCode">Código QR rotativo escaneado en un kiosco (prueba presencia sin depender del GPS).</param>
/// <param name="LocationMocked">La app móvil indica que el sistema operativo marcó la ubicación como simulada.</param>
/// <param name="SelfieId">Selfie recién subida desde la app (obligatoria en la app 1.1.0 o posterior).</param>
public sealed record RegisterAccessCommand(
    Guid EmployeeId,
    AccessKind Kind,
    DateTimeOffset? OccurredAtUtc,
    double? Latitude,
    double? Longitude,
    AccessSource Source,
    double? AccuracyMeters = null,
    string? KioskCode = null,
    bool LocationMocked = false,
    Guid? SelfieId = null);

public sealed record AccessRegisteredDto(Guid Id, AccessKind Kind, DateTimeOffset OccurredAtUtc, bool? WithinGeofence);

public sealed class RegisterAccessValidator : AbstractValidator<RegisterAccessCommand>
{
    public RegisterAccessValidator()
    {
        RuleFor(x => x.EmployeeId).NotEmpty();
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Source).IsInEnum();
        RuleFor(x => x.Latitude).InclusiveBetween(-90, 90).When(x => x.Latitude.HasValue);
        RuleFor(x => x.Longitude).InclusiveBetween(-180, 180).When(x => x.Longitude.HasValue);
        RuleFor(x => x.AccuracyMeters).InclusiveBetween(0, 100_000).When(x => x.AccuracyMeters.HasValue);
        RuleFor(x => x.KioskCode).MaximumLength(120);
        RuleFor(x => x).Must(x => x.Latitude.HasValue == x.Longitude.HasValue)
            .WithMessage("Latitud y longitud deben enviarse juntas.");
    }
}

/// <summary>
/// Registra un acceso validando secuencia, empleado activo, equipo autorizado, geocerca (o código de kiosco) y
/// precisión del GPS; luego recalcula la asistencia. Todo intento rechazado queda guardado.
/// </summary>
public sealed class RegisterAccessHandler(
    IEmployeeRepository employees,
    IWorkSiteRepository workSites,
    ITenantRepository tenants,
    IAccessEventRepository accessEvents,
    IDeviceRepository devices,
    IKioskRepository kiosks,
    AttendanceService attendanceService,
    ScheduleResolver schedules,
    ICurrentUser currentUser,
    Employees.TeamScope scope,
    IUnitOfWork unitOfWork,
    IRealtimeNotifier realtime,
    TimeProvider clock,
    IFaceRepository? faces = null)
{
    /// <summary>Tolerancia de desfase de reloj de dispositivos móviles.</summary>
    private static readonly TimeSpan MaxFutureSkew = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Desde esta versión la app envía selfie en cada movimiento. Las versiones anteriores siguen funcionando,
    /// para no dejar sin servicio a quien aún no actualiza.
    /// </summary>
    public static readonly Version SelfieRequiredFrom = new(1, 1, 0);

    private AccessSelfie? _selfie;

    public async Task<Result<AccessRegisteredDto>> HandleAsync(RegisterAccessCommand command, CancellationToken ct)
    {
        // Un empleado solo registra su propio acceso; el supervisor, el de su equipo; el administrador, el de cualquiera.
        if (!await scope.CanSeeAsync(command.EmployeeId, ct))
        {
            return Error.Forbidden("access.not_allowed", "No puedes registrar accesos de ese empleado.");
        }

        var employee = await employees.GetAsync(command.EmployeeId, ct);
        if (employee is null)
        {
            return Error.NotFound("employee.not_found", "El empleado no existe.");
        }

        if (!employee.IsActive)
        {
            return Error.Conflict("employee.inactive", "El empleado está dado de baja.");
        }

        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        if (tenant is null)
        {
            return Error.NotFound("tenant.not_found", "La empresa no existe.");
        }

        var now = clock.GetUtcNow();
        var occurredAt = (command.OccurredAtUtc ?? now).ToUniversalTime();
        if (occurredAt > now + MaxFutureSkew)
        {
            return new Error("access.future_timestamp", "La fecha del registro no puede estar en el futuro.");
        }

        var selfService = currentUser.EmployeeId == command.EmployeeId;
        var tz = TimeZoneInfo.FindSystemTimeZoneById(tenant.TimeZoneId);
        var date = await schedules.WorkDateOfAsync(employee, occurredAt, tz, ct);
        var (startUtc, endUtc) = await schedules.BoundsAsync(employee, date, tz, ct);

        // Zona del día según la modalidad del empleado: su sede (oficina), su domicilio (home office) o ninguna (libre).
        // Se resuelve antes de cualquier rechazo para que cada intento guarde contra qué zona se evaluó.
        var site = employee.WorkSiteId is { } siteId ? await workSites.GetAsync(siteId, ct) : null;
        var zone = Domain.Employees.WorkZone.Resolve(employee, site, date.DayOfWeek);
        var zoneSnapshot = ZoneSnapshot.From(zone);
        Guid? deviceId = null;
        EmployeeDevice? trackedDevice = null;

        var lastKind = await accessEvents.LastKindAsync(command.EmployeeId, startUtc, endUtc, ct);
        var sequence = AccessSequence.Validate(lastKind, command.Kind);
        if (sequence.IsFailure)
        {
            if (selfService)
            {
                await RecordAttemptAsync(command, AccessRejection.InvalidSequence, now, DistanceOrNull(zone, command), deviceId, zoneSnapshot, ct);
            }

            return sequence.Error!;
        }

        // Equipo desde el que registra el propio empleado (navegador de computadora o celular).
        if (selfService && command.Source != AccessSource.Import)
        {
            var device = await TrackDeviceAsync(employee.Id, tenant.RequireApprovedDevices, now, ct);
            trackedDevice = device;
            deviceId = device.Id;
            if (tenant.RequireApprovedDevices && !device.IsApproved)
            {
                await RecordAttemptAsync(command, AccessRejection.UnapprovedDevice, now, DistanceOrNull(zone, command), deviceId, zoneSnapshot, ct);
                return Error.Forbidden(
                    "access.device_not_approved",
                    device.Approval == DeviceApproval.Blocked
                        ? "Este equipo está bloqueado para registrar asistencia. Usa tu equipo autorizado o habla con tu administrador."
                        : "Este equipo aún no está autorizado para registrar asistencia. Pide a tu administrador que lo autorice en Dispositivos.");
            }
        }

        // Verificación por selfie (app 1.1.0 o posterior): selfie de referencia vigente y una selfie recién tomada para este movimiento.
        if (faces is not null && selfService && command.KioskCode is null && trackedDevice is { Kind: DeviceKind.MobileApp }
            && DeviceInfo.TryGetAppVersion(currentUser.UserAgent, out var appVersion) && appVersion >= SelfieRequiredFrom)
        {
            var enrollment = await faces.GetEnrollmentAsync(command.EmployeeId, ct);
            if (enrollment is null || !enrollment.IsValidAt(now))
            {
                await RecordAttemptAsync(command, AccessRejection.SelfieRequired, now, DistanceOrNull(zone, command), deviceId, zoneSnapshot, ct);
                return Error.Forbidden(
                    "face.enrollment_required",
                    enrollment is null
                        ? "Antes de registrar debes tomarte tu selfie de verificación."
                        : "Por seguridad, tu selfie de verificación venció. Tómala de nuevo para continuar.");
            }

            var selfie = command.SelfieId is { } selfieId ? await faces.GetSelfieAsync(selfieId, ct) : null;
            if (selfie is null || !selfie.IsAvailableFor(command.EmployeeId, now))
            {
                await RecordAttemptAsync(command, AccessRejection.SelfieRequired, now, DistanceOrNull(zone, command), deviceId, zoneSnapshot, ct);
                return Error.Forbidden("face.selfie_required", "Necesitamos una selfie reciente para registrar. Tómala e inténtalo de nuevo.");
            }

            _selfie = selfie;
        }

        // Kiosco: el código QR rotativo prueba que la persona está frente a la tableta; sustituye a la geocerca.
        Kiosk? kiosk = null;
        if (command.KioskCode is { Length: > 0 } code)
        {
            kiosk = Kiosk.KioskIdOf(code) is { } kioskId ? await kiosks.GetAsync(kioskId, ct) : null;
            if (kiosk is null || !kiosk.IsActive || !kiosk.Accepts(code, now))
            {
                if (selfService)
                {
                    await RecordAttemptAsync(command, AccessRejection.InvalidKioskCode, now, DistanceOrNull(zone, command), deviceId, zoneSnapshot, ct);
                }

                return Error.Forbidden("access.kiosk_code_invalid", "El código del kiosco ya venció o no es válido. Escanea el código que aparece ahora en la pantalla.");
            }
        }

        // App nativa: la ubicación manda. Sin kiosco, siempre se exige ubicación real y precisa, aunque la zona no sea estricta.
        if (kiosk is null && selfService && trackedDevice is { Kind: DeviceKind.MobileApp })
        {
            if (command.LocationMocked)
            {
                await RecordAttemptAsync(command, AccessRejection.MockedLocation, now, DistanceOrNull(zone, command), deviceId, zoneSnapshot, ct);
                return Error.Forbidden(
                    "access.location_mocked",
                    "Detectamos una ubicación simulada. Desactiva las apps de ubicación falsa e inténtalo de nuevo.");
            }

            if (command.Latitude is null || command.Longitude is null)
            {
                await RecordAttemptAsync(command, AccessRejection.LocationRequired, now, null, deviceId, zoneSnapshot, ct);
                return Error.Forbidden(
                    "access.location_required",
                    "La app necesita tu ubicación para registrar. Activa el permiso de ubicación en Ajustes e inténtalo de nuevo.");
            }

            if (command.AccuracyMeters is not { } appAccuracy || appAccuracy > tenant.MaxGpsAccuracyMeters)
            {
                await RecordAttemptAsync(command, AccessRejection.LowAccuracy, now, DistanceOrNull(zone, command), deviceId, zoneSnapshot, ct);
                var reading = command.AccuracyMeters is { } reported ? $"±{Math.Round(reported)} m" : "sin precisión";
                return Error.Forbidden(
                    "access.low_accuracy",
                    $"Tu ubicación tiene poca precisión ({reading}; el máximo es {tenant.MaxGpsAccuracyMeters} m). Activa el GPS de alta precisión o sal a un lugar abierto e inténtalo de nuevo.");
            }
        }

        bool? withinGeofence = kiosk is not null ? true : null;
        if (kiosk is null && zone is not null && command.Latitude is { } lat && command.Longitude is { } lon)
        {
            withinGeofence = zone.Contains(lat, lon);
        }

        // Modo estricto: solo aplica cuando el empleado registra su propio acceso (no cuando un administrador lo captura por él).
        if (kiosk is null && zone is { Strict: true } && selfService)
        {
            var place = zone.Kind == Domain.Employees.WorkZoneKind.Home ? "tu domicilio" : zone.Name;
            if (command.Latitude is not { } checkLat || command.Longitude is not { } checkLon)
            {
                await RecordAttemptAsync(command, AccessRejection.LocationRequired, now, null, deviceId, zoneSnapshot, ct);
                return Error.Forbidden(
                    "access.location_required",
                    $"Necesitamos tu ubicación para registrar en {place}. Activa el permiso de ubicación del navegador e inténtalo de nuevo.");
            }

            var distance = zone.DistanceTo(checkLat, checkLon);

            // Una lectura imprecisa (±2 km) podría caer dentro de la geocerca por casualidad: se exige un mínimo.
            if (command.AccuracyMeters is { } accuracy && accuracy > tenant.MaxGpsAccuracyMeters)
            {
                await RecordAttemptAsync(command, AccessRejection.LowAccuracy, now, (int)Math.Round(distance), deviceId, zoneSnapshot, ct);
                return Error.Forbidden(
                    "access.low_accuracy",
                    $"Tu ubicación tiene poca precisión (±{Math.Round(accuracy)} m; el máximo es {tenant.MaxGpsAccuracyMeters} m). Activa el GPS de alta precisión o sal a un lugar abierto e inténtalo de nuevo.");
            }

            if (distance > zone.RadiusMeters)
            {
                await RecordAttemptAsync(command, AccessRejection.OutsideGeofence, now, (int)Math.Round(distance), deviceId, zoneSnapshot, ct);
                return Error.Forbidden(
                    "access.outside_geofence",
                    zone.Kind == Domain.Employees.WorkZoneKind.Home
                        ? $"Hoy te toca home office y estás a {Math.Round(distance)} m de tu domicilio. Para registrar debes estar a {zone.RadiusMeters} m o menos de casa."
                        : $"Estás a {Math.Round(distance)} m de {zone.Name}. Para registrar debes estar a {zone.RadiusMeters} m o menos del punto de registro.");
            }
        }

        var source = kiosk is not null ? AccessSource.Kiosk : ResolveSource(command.Source, trackedDevice);
        var accessEvent = AccessEvent.Create(
            currentUser.TenantId,
            command.EmployeeId,
            command.Kind,
            occurredAt,
            now,
            source,
            command.Latitude,
            command.Longitude,
            withinGeofence,
            deviceId,
            source == AccessSource.Import ? null : currentUser.IpAddress,
            source != AccessSource.Import && selfService,
            command.AccuracyMeters,
            kioskId: kiosk?.Id);

        // Con kiosco la prueba de presencia es el QR, no la geocerca: no se guarda zona.
        if (kiosk is null)
        {
            accessEvent.RecordZone(zoneSnapshot);
        }

        accessEvents.Add(accessEvent);
        _selfie?.LinkToEvent(accessEvent.Id);

        var recalculated = await attendanceService.RecalculateAsync(currentUser.TenantId, command.EmployeeId, date, ct, accessEvent);
        if (recalculated.IsFailure)
        {
            return recalculated.Error!;
        }

        await unitOfWork.SaveChangesAsync(ct);

        // Ya guardado: se avisa en vivo a los paneles de la empresa (si falla, el registro no se pierde).
        await realtime.AccessRegisteredAsync(
            currentUser.TenantId,
            new AccessActivity(employee.Id, employee.FullName, accessEvent.Kind, accessEvent.OccurredAtUtc, accessEvent.WithinGeofence, accessEvent.Source),
            ct);

        return new AccessRegisteredDto(accessEvent.Id, accessEvent.Kind, accessEvent.OccurredAtUtc, accessEvent.WithinGeofence);
    }

    /// <summary>
    /// El origen lo decide el servidor con el equipo detectado, no lo que declare el cliente: la app nativa siempre es
    /// "Mobile" y un navegador que se declare "Mobile" se registra como "Web". Sin agente reconocible se respeta lo enviado.
    /// </summary>
    private static AccessSource ResolveSource(AccessSource declared, EmployeeDevice? device)
    {
        if (device is null || declared is AccessSource.Import or AccessSource.Correction or AccessSource.Kiosk)
        {
            return declared;
        }

        if (device.Kind == DeviceKind.MobileApp)
        {
            return AccessSource.Mobile;
        }

        return declared == AccessSource.Mobile && device.Platform != "Desconocido" ? AccessSource.Web : declared;
    }

    /// <summary>Guarda el intento rechazado de inmediato: el registro no procede, pero el intento debe quedar en el reporte.</summary>
    private async Task RecordAttemptAsync(
        RegisterAccessCommand command,
        AccessRejection reason,
        DateTimeOffset now,
        int? distance,
        Guid? deviceId,
        ZoneSnapshot? zone,
        CancellationToken ct)
    {
        var attempt = AccessAttempt.Create(
            currentUser.TenantId, command.EmployeeId, command.Kind, reason, now, command.Latitude, command.Longitude, distance, currentUser.IpAddress);
        attempt.SetAccuracy(command.AccuracyMeters);
        attempt.RecordContext(deviceId, zone);
        _selfie?.LinkToAttempt(attempt.Id);
        devices.AddAttempt(attempt);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Distancia a la zona cuando hay zona y coordenadas (para dejarla en el intento aunque el motivo sea otro).</summary>
    private static int? DistanceOrNull(Domain.Employees.WorkZone? zone, RegisterAccessCommand command) =>
        zone is not null && command.Latitude is { } lat && command.Longitude is { } lon ? (int)Math.Round(zone.DistanceTo(lat, lon)) : null;

    /// <summary>
    /// Ubica o da de alta el equipo. Si la empresa exige equipos autorizados, el primer equipo del empleado queda
    /// vinculado automáticamente y los siguientes quedan pendientes de autorización.
    /// </summary>
    private async Task<EmployeeDevice> TrackDeviceAsync(Guid employeeId, bool requireApproval, DateTimeOffset now, CancellationToken ct)
    {
        var info = DeviceInfo.Parse(currentUser.UserAgent);
        var device = await devices.FindAsync(employeeId, info.Fingerprint, ct);
        if (device is null)
        {
            var hasApproved = requireApproval
                && (await devices.ListAsync(new HashSet<Guid> { employeeId }, ct)).Any(d => d.IsApproved);
            device = EmployeeDevice.Register(currentUser.TenantId, employeeId, info, currentUser.IpAddress, now);
            if (hasApproved)
            {
                device.MarkPending();
            }

            devices.Add(device);
        }
        else
        {
            device.Touch(currentUser.IpAddress, now);
        }

        return device;
    }
}
