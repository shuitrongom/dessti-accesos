using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Notifications;

public enum PushPlatform
{
    Android = 1,
    Ios = 2,
}

/// <summary>
/// Teléfono de un empleado registrado para recibir notificaciones push. El token lo entrega Firebase (FCM) y puede
/// cambiar o dejar de ser válido; un teléfono compartido se reasigna al último usuario que inició sesión en él.
/// </summary>
public sealed class PushDevice : TenantEntity
{
    public const int MaxTokenLength = 512;
    public const int MinTokenLength = 20;

    private PushDevice() => Token = string.Empty;

    public Guid UserId { get; private set; }
    public Guid? EmployeeId { get; private set; }
    public PushPlatform Platform { get; private set; }
    public string Token { get; private set; }
    public string? DeviceName { get; private set; }
    public string? AppVersion { get; private set; }
    public DateTimeOffset RegisteredAtUtc { get; private set; }
    public DateTimeOffset LastSeenAtUtc { get; private set; }

    public static Result<PushDevice> Create(
        Guid tenantId, Guid userId, Guid? employeeId, PushPlatform platform, string token, string? deviceName, string? appVersion, DateTimeOffset nowUtc)
    {
        if (CheckToken(token) is { } error)
        {
            return error;
        }

        return new PushDevice
        {
            TenantId = tenantId,
            UserId = userId,
            EmployeeId = employeeId,
            Platform = platform,
            Token = token.Trim(),
            DeviceName = Clean(deviceName, 100),
            AppVersion = Clean(appVersion, 20),
            RegisteredAtUtc = nowUtc,
            LastSeenAtUtc = nowUtc,
        };
    }

    /// <summary>El mismo token vuelve a registrarse: se actualiza de quién es y cuándo se vio por última vez.</summary>
    public void Refresh(Guid userId, Guid? employeeId, PushPlatform platform, string? deviceName, string? appVersion, DateTimeOffset nowUtc)
    {
        UserId = userId;
        EmployeeId = employeeId;
        Platform = platform;
        DeviceName = Clean(deviceName, 100);
        AppVersion = Clean(appVersion, 20);
        LastSeenAtUtc = nowUtc;
    }

    public static Error? CheckToken(string? token) =>
        token is null || token.Trim().Length is < MinTokenLength or > MaxTokenLength
            ? new Error("push.token_invalid", "El token de notificaciones no es válido.")
            : null;

    private static string? Clean(string? text, int max) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Trim()[..Math.Min(text.Trim().Length, max)];
}
