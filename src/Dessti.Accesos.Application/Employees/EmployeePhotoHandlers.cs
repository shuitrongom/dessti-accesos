using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Employees;

namespace Dessti.Accesos.Application.Employees;

public sealed record EmployeePhotoDto(Guid EmployeeId, string? PhotoVersion);

public sealed record EmployeePhotoFile(byte[] Content, string ContentType, string ETag);

/// <summary>
/// Foto de perfil de los empleados.
///   • Subir o quitar: el administrador cualquiera; cada empleado, la suya.
///   • Ver: según el alcance de visibilidad (administrador todos, supervisor su equipo, empleado la suya).
/// </summary>
public sealed class EmployeePhotoHandlers(
    IEmployeeRepository employees,
    IImageProcessor images,
    TeamScope scope,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>Tope del archivo original que se acepta (se reduce al normalizarlo).</summary>
    public const int MaxUploadBytes = 5 * 1024 * 1024;

    private static readonly Error NotFound = Error.NotFound("employee.not_found", "El empleado no existe.");

    private bool CanChange(Guid employeeId) => currentUser.IsInRole(Roles.Admin) || currentUser.EmployeeId == employeeId;

    public async Task<Result<EmployeePhotoDto>> UploadAsync(Guid employeeId, byte[] original, CancellationToken ct)
    {
        if (!CanChange(employeeId))
        {
            return Error.Forbidden("photo.forbidden", "Solo puedes cambiar tu propia foto.");
        }

        if (original.Length == 0)
        {
            return new Error("photo.empty", "El archivo está vacío.");
        }

        if (original.Length > MaxUploadBytes)
        {
            return new Error("photo.too_large", $"La foto debe pesar como máximo {MaxUploadBytes / (1024 * 1024)} MB.");
        }

        var employee = await employees.GetAsync(employeeId, ct);
        if (employee is null)
        {
            return NotFound;
        }

        var normalized = images.NormalizeAvatar(original);
        if (normalized.IsFailure)
        {
            return normalized.Error!;
        }

        var now = clock.GetUtcNow();
        var existing = await employees.GetPhotoAsync(employeeId, ct);
        if (existing is null)
        {
            employees.AddPhoto(EmployeePhoto.Create(employee.TenantId, employeeId, normalized.Value.ContentType, normalized.Value.Content, now));
        }
        else
        {
            existing.Replace(normalized.Value.ContentType, normalized.Value.Content, now);
        }

        employee.MarkPhotoUpdated(now);
        await unitOfWork.SaveChangesAsync(ct);
        return new EmployeePhotoDto(employeeId, EmployeePhoto.VersionOf(employee.PhotoUpdatedAtUtc));
    }

    public async Task<Result<EmployeePhotoDto>> RemoveAsync(Guid employeeId, CancellationToken ct)
    {
        if (!CanChange(employeeId))
        {
            return Error.Forbidden("photo.forbidden", "Solo puedes cambiar tu propia foto.");
        }

        var employee = await employees.GetAsync(employeeId, ct);
        if (employee is null)
        {
            return NotFound;
        }

        if (await employees.GetPhotoAsync(employeeId, ct) is { } existing)
        {
            employees.RemovePhoto(existing);
        }

        employee.ClearPhoto();
        await unitOfWork.SaveChangesAsync(ct);
        return new EmployeePhotoDto(employeeId, null);
    }

    /// <summary>Null si no existe o no la puede ver (se responde igual para no revelar qué empleados existen).</summary>
    public async Task<EmployeePhotoFile?> GetAsync(Guid employeeId, CancellationToken ct)
    {
        if (!await scope.CanSeeAsync(employeeId, ct))
        {
            return null;
        }

        var photo = await employees.GetPhotoAsync(employeeId, ct);
        return photo is null
            ? null
            : new EmployeePhotoFile(photo.Content, photo.ContentType, EmployeePhoto.VersionOf(photo.UpdatedAtUtc)!);
    }
}
