using Dessti.Accesos.Domain.Access;

namespace Dessti.Accesos.Application.Abstractions;

/// <summary>Acceso recién registrado, tal como se difunde en tiempo real.</summary>
public sealed record AccessActivity(
    Guid EmployeeId,
    string EmployeeName,
    AccessKind Kind,
    DateTimeOffset OccurredAtUtc,
    bool? WithinGeofence,
    AccessSource Source);

/// <summary>
/// Difusión de eventos en tiempo real. Es de mejor esfuerzo: las implementaciones no deben lanzar
/// excepciones, porque un aviso que no llega no debe deshacer una operación ya guardada.
/// </summary>
public interface IRealtimeNotifier
{
    Task AccessRegisteredAsync(Guid tenantId, AccessActivity activity, CancellationToken ct);
}
