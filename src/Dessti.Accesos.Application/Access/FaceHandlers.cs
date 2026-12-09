using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Employees;

namespace Dessti.Accesos.Application.Access;

public interface IFaceRepository
{
    Task<FaceEnrollment?> GetEnrollmentAsync(Guid employeeId, CancellationToken ct);

    void AddEnrollment(FaceEnrollment enrollment);

    Task<AccessSelfie?> GetSelfieAsync(Guid id, CancellationToken ct);

    /// <summary>La selfie de un movimiento: el identificador puede ser el de un registro o el de un intento rechazado.</summary>
    Task<AccessSelfie?> GetSelfieOfMovementAsync(Guid movementId, CancellationToken ct);

    void AddSelfie(AccessSelfie selfie);

    /// <summary>Elimina las selfies tomadas antes de la fecha indicada. Devuelve cuántas se borraron.</summary>
    Task<int> DeleteSelfiesOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken ct);
}

/// <param name="Reason">"first" (nunca se ha enrolado) o "expired" (venció a los 90 días); null si está vigente.</param>
public sealed record FaceStatusDto(
    bool Enrolled,
    bool NeedsEnrollment,
    string? Reason,
    DateTimeOffset? EnrolledAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    int ValidityDays,
    string ConsentVersion);

public sealed record SelfieDto(Guid Id);

public sealed record SelfieReviewDto(Guid Id, FaceReview Review);

/// <param name="LivenessPassed">Prueba de vida del teléfono: true superada, false fallida, null no realizada.</param>
public sealed record SelfieInfoDto(Guid Id, DateTimeOffset TakenAtUtc, FaceReview Review, double? MatchScore, bool? LivenessPassed);

public sealed record FaceImage(byte[] Content, string ContentType);

/// <summary>
/// Verificación por selfie de la app:
///   • Enrolamiento: la primera vez (y cada 90 días) el empleado se toma una selfie de referencia, con su consentimiento.
///   • Selfie por movimiento: antes de cada entrada, comida, regreso y salida se sube una selfie que queda ligada al registro.
///   • Revisión: administradores y supervisores ven la selfie junto a la de referencia y la marcan.
/// Las selfies se eliminan a los 90 días.
/// </summary>
public sealed class FaceHandlers(
    IFaceRepository faces,
    IEmployeeRepository employees,
    IImageProcessor images,
    TeamScope scope,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public const int MaxUploadBytes = 5 * 1024 * 1024;

    private static FaceStatusDto StatusOf(FaceEnrollment? enrollment, DateTimeOffset now)
    {
        if (enrollment is null)
        {
            return new FaceStatusDto(false, true, "first", null, null, FaceEnrollment.ValidityDays, FaceEnrollment.CurrentConsentVersion);
        }

        var valid = enrollment.IsValidAt(now);
        return new FaceStatusDto(
            true,
            !valid,
            valid ? null : "expired",
            enrollment.EnrolledAtUtc,
            enrollment.ExpiresAtUtc,
            FaceEnrollment.ValidityDays,
            FaceEnrollment.CurrentConsentVersion);
    }

    private Result<Guid> OwnEmployee() =>
        currentUser.EmployeeId is { } id
            ? id
            : Error.Forbidden("face.no_employee", "Tu usuario no está asociado a un empleado.");

    private Result<ProcessedImage> Prepare(byte[] original)
    {
        if (original.Length == 0)
        {
            return new Error("face.empty", "No se recibió la imagen.");
        }

        if (original.Length > MaxUploadBytes)
        {
            return new Error("face.too_large", $"La imagen debe pesar como máximo {MaxUploadBytes / (1024 * 1024)} MB.");
        }

        return images.NormalizeAvatar(original);
    }

    public async Task<Result<FaceStatusDto>> StatusAsync(CancellationToken ct)
    {
        var own = OwnEmployee();
        if (own.IsFailure)
        {
            return own.Error!;
        }

        return StatusOf(await faces.GetEnrollmentAsync(own.Value, ct), clock.GetUtcNow());
    }

    public async Task<Result<FaceStatusDto>> EnrollAsync(byte[] original, bool consent, CancellationToken ct)
    {
        var own = OwnEmployee();
        if (own.IsFailure)
        {
            return own.Error!;
        }

        if (!consent)
        {
            return new Error("face.consent_required", "Para continuar debes aceptar el aviso sobre tu selfie de verificación.");
        }

        var normalized = Prepare(original);
        if (normalized.IsFailure)
        {
            return normalized.Error!;
        }

        var employee = await employees.GetAsync(own.Value, ct);
        if (employee is null || !employee.IsActive)
        {
            return Error.NotFound("employee.not_found", "El empleado no existe o está dado de baja.");
        }

        var now = clock.GetUtcNow();
        var existing = await faces.GetEnrollmentAsync(own.Value, ct);
        if (existing is null)
        {
            existing = FaceEnrollment.Create(employee.TenantId, own.Value, normalized.Value.ContentType, normalized.Value.Content, now);
            faces.AddEnrollment(existing);
        }
        else
        {
            existing.Renew(normalized.Value.ContentType, normalized.Value.Content, now);
        }

        await unitOfWork.SaveChangesAsync(ct);
        return StatusOf(existing, now);
    }

    public async Task<Result<SelfieDto>> UploadSelfieAsync(byte[] original, bool? livenessPassed, CancellationToken ct)
    {
        var own = OwnEmployee();
        if (own.IsFailure)
        {
            return own.Error!;
        }

        var now = clock.GetUtcNow();
        var enrollment = await faces.GetEnrollmentAsync(own.Value, ct);
        if (enrollment is null || !enrollment.IsValidAt(now))
        {
            return Error.Forbidden("face.enrollment_required", "Por seguridad debes tomar de nuevo tu selfie de verificación.");
        }

        var normalized = Prepare(original);
        if (normalized.IsFailure)
        {
            return normalized.Error!;
        }

        var selfie = AccessSelfie.Create(currentUser.TenantId, own.Value, normalized.Value.ContentType, normalized.Value.Content, livenessPassed, now);
        faces.AddSelfie(selfie);
        await unitOfWork.SaveChangesAsync(ct);
        return new SelfieDto(selfie.Id);
    }

    /// <summary>Null si no existe o el usuario no la puede ver (se responde igual para no revelar qué existe).</summary>
    public async Task<FaceImage?> GetSelfieImageAsync(Guid id, CancellationToken ct) =>
        await ImageOfAsync(await faces.GetSelfieAsync(id, ct), ct);

    public async Task<FaceImage?> GetMovementSelfieAsync(Guid movementId, CancellationToken ct) =>
        await ImageOfAsync(await faces.GetSelfieOfMovementAsync(movementId, ct), ct);

    /// <summary>Datos de la selfie de un movimiento (para revisarla); null si no existe o no la puede ver.</summary>
    public async Task<SelfieInfoDto?> GetMovementSelfieInfoAsync(Guid movementId, CancellationToken ct)
    {
        var selfie = await faces.GetSelfieOfMovementAsync(movementId, ct);
        return selfie is not null && await scope.CanSeeAsync(selfie.EmployeeId, ct)
            ? new SelfieInfoDto(selfie.Id, selfie.TakenAtUtc, selfie.Review, selfie.MatchScore, selfie.LivenessPassed)
            : null;
    }

    private async Task<FaceImage?> ImageOfAsync(AccessSelfie? selfie, CancellationToken ct) =>
        selfie is not null && await scope.CanSeeAsync(selfie.EmployeeId, ct) ? new FaceImage(selfie.Content, selfie.ContentType) : null;

    public async Task<FaceImage?> GetEnrollmentImageAsync(Guid employeeId, CancellationToken ct)
    {
        if (!await scope.CanSeeAsync(employeeId, ct))
        {
            return null;
        }

        var enrollment = await faces.GetEnrollmentAsync(employeeId, ct);
        return enrollment is null ? null : new FaceImage(enrollment.Content, enrollment.ContentType);
    }

    /// <summary>Marca una selfie como verificada, para revisar o sospechosa. Solo administradores y supervisores del empleado.</summary>
    public async Task<Result<SelfieReviewDto>> ReviewAsync(Guid selfieId, FaceReview review, CancellationToken ct)
    {
        if (!currentUser.IsInRole(Roles.Admin) && !currentUser.IsInRole(Roles.Supervisor))
        {
            return Error.Forbidden("face.review_forbidden", "No tienes permiso para revisar selfies.");
        }

        var selfie = await faces.GetSelfieAsync(selfieId, ct);
        if (selfie is null || !await scope.CanSeeAsync(selfie.EmployeeId, ct))
        {
            return Error.NotFound("face.not_found", "La selfie no existe.");
        }

        selfie.SetReview(review, currentUser.UserId, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        return new SelfieReviewDto(selfie.Id, selfie.Review);
    }

}

/// <summary>Retención: borra las selfies de movimientos con más de 90 días. Lo ejecuta el proceso en segundo plano, empresa por empresa.</summary>
public sealed class SelfieRetentionService(IFaceRepository faces, TimeProvider clock)
{
    public async Task<int> PurgeExpiredAsync(CancellationToken ct) =>
        await faces.DeleteSelfiesOlderThanAsync(clock.GetUtcNow().AddDays(-AccessSelfie.RetentionDays), ct);
}
