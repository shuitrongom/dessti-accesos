using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Application.Abstractions;

public static class Roles
{
    /// <summary>Operador de la plataforma: administra empresas y cuotas. No pertenece a ninguna empresa.</summary>
    public const string SuperAdmin = "SuperAdmin";

    /// <summary>Administrador de un grupo de empresas: crea empresas del grupo, entra a cada una y ve tableros consolidados.</summary>
    public const string GroupAdmin = "GroupAdmin";

    public const string Admin = "Admin";
    public const string Supervisor = "Supervisor";
    public const string Employee = "Employee";
}

/// <summary>Usuario autenticado de la petición actual.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }

    /// <summary>Empresa del usuario. Guid.Empty para el super administrador.</summary>
    Guid TenantId { get; }

    Guid? EmployeeId { get; }
    string? IpAddress { get; }

    /// <summary>Agente de usuario del navegador o app que hace la petición (para identificar el equipo).</summary>
    string? UserAgent { get; }

    bool IsInRole(string role);
}

/// <summary>Genera contraseñas temporales aleatorias que cumplen la política de contraseñas.</summary>
public interface ITemporaryPasswordGenerator
{
    string Generate();
}

public sealed record TokenPair(string AccessToken, DateTimeOffset AccessTokenExpiresAtUtc, string RefreshToken, DateTimeOffset RefreshTokenExpiresAtUtc);

/// <param name="TenantId">Null únicamente para el super administrador.</param>
/// <param name="MustChangePassword">Contraseña temporal: la persona debe cambiarla en su primer acceso.</param>
public sealed record NewUser(Guid? TenantId, string Email, string Password, string Role, Guid? EmployeeId, bool MustChangePassword = false);

/// <summary>Resultado del primer paso del inicio de sesión: la sesión, o un reto si la cuenta tiene segundo factor.</summary>
/// <param name="TwoFactorChallenge">Reto firmado de corta vida que acompaña al código del autenticador.</param>
public sealed record LoginOutcome(TokenPair? Tokens, string? TwoFactorChallenge);

/// <param name="SharedKey">Clave para capturar a mano en la app autenticadora (agrupada en bloques de 4).</param>
/// <param name="AuthenticatorUri">URI otpauth:// para el código QR.</param>
public sealed record TwoFactorSetup(string SharedKey, string AuthenticatorUri);

/// <summary>Segundo factor con app autenticadora (TOTP, RFC 6238) y códigos de recuperación de un solo uso.</summary>
public interface ITwoFactorService
{
    Task<bool> IsEnabledAsync(Guid userId, CancellationToken ct);

    /// <summary>Genera una clave nueva (aún sin activar el segundo factor).</summary>
    Task<Result<TwoFactorSetup>> BeginSetupAsync(Guid userId, CancellationToken ct);

    /// <summary>Activa el segundo factor si el código es válido y devuelve los códigos de recuperación (se muestran una vez).</summary>
    Task<Result<IReadOnlyList<string>>> EnableAsync(Guid userId, string code, CancellationToken ct);

    /// <summary>Desactiva el segundo factor; exige un código vigente (o de recuperación).</summary>
    Task<Result> DisableAsync(Guid userId, string code, CancellationToken ct);
}

public interface IAuthService
{
    Task<Result<LoginOutcome>> LoginAsync(string email, string password, string? ipAddress, CancellationToken ct);

    /// <summary>Segundo paso: valida el reto y el código del autenticador (o un código de recuperación) y entrega la sesión.</summary>
    Task<Result<TokenPair>> CompleteTwoFactorLoginAsync(string challenge, string code, string? ipAddress, CancellationToken ct);
    Task<Result<TokenPair>> RefreshAsync(string refreshToken, string? ipAddress, CancellationToken ct);
    Task<Result> RevokeAsync(string refreshToken, string? ipAddress, CancellationToken ct);

    /// <summary>Cambia la contraseña del usuario, cierra sus demás sesiones y entrega una sesión nueva.</summary>
    Task<Result<TokenPair>> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, string? ipAddress, CancellationToken ct);

    /// <summary>Valida de antemano que el correo esté libre y la contraseña cumpla la política.</summary>
    Task<Result> CanCreateUserAsync(string email, string password, CancellationToken ct);

    Task<Result<Guid>> CreateUserAsync(NewUser user, CancellationToken ct);

    /// <summary>
    /// Activa o desactiva la cuenta ligada a un empleado; al desactivar revoca sus sesiones.
    /// No guarda: el llamador confirma con <see cref="IUnitOfWork"/>.
    /// </summary>
    Task SetEmployeeAccessAsync(Guid employeeId, bool active, CancellationToken ct);

    /// <summary>
    /// Inicia el restablecimiento de contraseña. Para no revelar qué correos existen, nunca indica
    /// si el correo estaba registrado: si existe y está activo, devuelve el token y el nombre para el correo.
    /// </summary>
    /// <param name="shortCode">true: genera un código corto para escribirlo en la app (en vez de un enlace largo).</param>
    Task<PasswordResetRequest?> BeginPasswordResetAsync(string email, CancellationToken ct, bool shortCode = false);

    /// <summary>Completa el restablecimiento con el token recibido por correo.</summary>
    Task<Result> ResetPasswordAsync(string token, string newPassword, string? ipAddress, CancellationToken ct);

    /// <summary>Cuenta de acceso de cada empleado indicado (solo los que tienen cuenta), dentro de la empresa activa.</summary>
    Task<IReadOnlyDictionary<Guid, EmployeeAccount>> GetEmployeeAccountsAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken ct);

    /// <summary>
    /// Cambia el rol de la cuenta del empleado (Employee, Supervisor o Admin). Protege al último administrador
    /// de la empresa y cierra las sesiones del usuario para que el nuevo rol aplique de inmediato.
    /// </summary>
    Task<Result> SetEmployeeRoleAsync(Guid employeeId, string role, CancellationToken ct);

    /// <summary>Asigna una contraseña temporal (obligatoria de cambiar), desbloquea la cuenta y cierra sus sesiones.</summary>
    Task<Result> SetTemporaryPasswordAsync(Guid employeeId, string temporaryPassword, CancellationToken ct);

    /// <summary>Levanta el bloqueo por intentos fallidos sin cambiar la contraseña.</summary>
    Task<Result> UnlockEmployeeAsync(Guid employeeId, CancellationToken ct);

    /// <summary>Como <see cref="SetTemporaryPasswordAsync"/> pero por cuenta (super administrador con administradores de empresa).</summary>
    Task<Result> SetTemporaryPasswordForUserAsync(Guid userId, string temporaryPassword, CancellationToken ct);

    /// <summary>Administrador de grupo: entra a una empresa de su grupo (o vuelve a la vista del grupo con null) y recibe una sesión nueva.</summary>
    Task<Result<TokenPair>> SwitchCompanyAsync(Guid userId, Guid? tenantId, string? ipAddress, CancellationToken ct);
}

/// <param name="Role">Rol efectivo de mayor jerarquía: Admin, Supervisor o Employee.</param>
/// <param name="IsLockedOut">Bloqueada temporalmente por intentos fallidos de contraseña.</param>
public sealed record EmployeeAccount(Guid UserId, string Role, bool IsActive, bool MustChangePassword, bool IsLockedOut = false);

/// <param name="Token">Token en claro que viaja en el enlace del correo; en la base solo se guarda su hash.</param>
/// <param name="CompanyName">Nombre de la empresa del usuario; null para el super administrador.</param>
public sealed record PasswordResetRequest(Guid UserId, string Email, string? DisplayName, string? CompanyName, string Token, int ExpiresMinutes);

/// <summary>
/// Firma de integridad de los registros (HMAC-SHA256). La llave vive en la configuración del servidor, nunca en la
/// base: quien tenga acceso solo a la base no puede alterar un registro sin que la firma deje de coincidir.
/// </summary>
public interface IIntegritySigner
{
    string Sign(string canonicalContent);

    bool Verify(string canonicalContent, string signature);
}

public static class IntegrityExtensions
{
    /// <summary>Huella del registro para el sello diario: su firma, o el SHA-256 de su contenido si es anterior a las firmas.</summary>
    public static string Fingerprint(this Domain.Access.AccessEvent accessEvent) =>
        accessEvent.Signature
        ?? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(accessEvent.CanonicalContent())));
}
