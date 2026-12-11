using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Tenants;
using Dessti.Accesos.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Dessti.Accesos.Infrastructure.Identity;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "dessti-accesos";
    public string Audience { get; set; } = "dessti-accesos-clients";

    /// <summary>Clave de firma HMAC. Mínimo 32 caracteres. Nunca debe estar en el repositorio.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 14;
}

public static class AppClaims
{
    public const string TenantId = "tenant_id";
    public const string EmployeeId = "employee_id";

    /// <summary>Grupo que administra el usuario (solo administradores de grupo).</summary>
    public const string GroupId = "group_id";

    /// <summary>Presente mientras la contraseña sea temporal; bloquea el resto de la API hasta que se cambie.</summary>
    public const string PasswordChangeRequired = "pwd_change";
}

internal sealed class AuthService(
    UserManager<AppUser> users,
    RoleManager<IdentityRole<Guid>> roles,
    AppDbContext db,
    IOptions<JwtOptions> jwtOptions,
    TimeProvider clock) : IAuthService, ITwoFactorService
{
    private static readonly Error InvalidCredentials = Error.Unauthorized("auth.invalid_credentials", "Credenciales inválidas.");
    private static readonly Error TenantSuspended = Error.Unauthorized("auth.tenant_suspended", "El acceso de tu empresa está suspendido. Contacta a tu proveedor.");
    private readonly JwtOptions _jwt = jwtOptions.Value;

    /// <summary>Vigencia del reto entre la contraseña y el código del autenticador.</summary>
    private static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);

    private static readonly Error InvalidCode = Error.Unauthorized("auth.two_factor_invalid", "El código no es válido o ya venció.");

    public async Task<Result<LoginOutcome>> LoginAsync(string email, string password, string? ipAddress, CancellationToken ct)
    {
        var first = await CheckCredentialsAsync(email, password, ct);
        if (first.IsFailure)
        {
            return first.Error!;
        }

        var user = first.Value;

        // Con segundo factor la contraseña sola no basta: se entrega un reto firmado y se espera el código.
        if (await users.GetTwoFactorEnabledAsync(user))
        {
            return new LoginOutcome(null, CreateChallenge(user));
        }

        await users.ResetAccessFailedCountAsync(user);
        var issued = await IssueAsync(user, ipAddress, ct);
        return issued.IsFailure ? issued.Error! : new LoginOutcome(issued.Value, null);
    }

    public async Task<Result<TokenPair>> CompleteTwoFactorLoginAsync(string challenge, string code, string? ipAddress, CancellationToken ct)
    {
        if (ReadChallenge(challenge) is not { } userId || await users.FindByIdAsync(userId.ToString()) is not { IsActive: true } user)
        {
            return Error.Unauthorized("auth.two_factor_expired", "La verificación venció. Vuelve a escribir tu contraseña.");
        }

        if (await users.IsLockedOutAsync(user))
        {
            return Error.Unauthorized("auth.locked_out", "Cuenta bloqueada temporalmente por intentos fallidos.");
        }

        if (!await VerifyCodeAsync(user, code))
        {
            await users.AccessFailedAsync(user);
            return InvalidCode;
        }

        if (await TenantAccessErrorAsync(user, ct) is { } tenantError)
        {
            return tenantError;
        }

        await users.ResetAccessFailedCountAsync(user);
        return await IssueAsync(user, ipAddress, ct);
    }

    public async Task<bool> IsEnabledAsync(Guid userId, CancellationToken ct) =>
        await users.FindByIdAsync(userId.ToString()) is { } user && await users.GetTwoFactorEnabledAsync(user);

    public async Task<Result<TwoFactorSetup>> BeginSetupAsync(Guid userId, CancellationToken ct)
    {
        if (await users.FindByIdAsync(userId.ToString()) is not { } user)
        {
            return Error.NotFound("auth.user_not_found", "El usuario no existe.");
        }

        if (await users.GetTwoFactorEnabledAsync(user))
        {
            return Error.Conflict("auth.two_factor_already_enabled", "El segundo factor ya está activo. Desactívalo primero para cambiar de app.");
        }

        await users.ResetAuthenticatorKeyAsync(user);
        var key = await users.GetAuthenticatorKeyAsync(user) ?? string.Empty;
        var label = Uri.EscapeDataString($"{_jwt.Issuer}:{user.Email}");
        var uri = $"otpauth://totp/{label}?secret={key}&issuer={Uri.EscapeDataString(_jwt.Issuer)}&digits=6&period=30";
        var grouped = string.Join(' ', Enumerable.Range(0, (key.Length + 3) / 4).Select(i => key.Substring(i * 4, Math.Min(4, key.Length - (i * 4))))).ToLowerInvariant();
        return new TwoFactorSetup(grouped, uri);
    }

    public async Task<Result<IReadOnlyList<string>>> EnableAsync(Guid userId, string code, CancellationToken ct)
    {
        if (await users.FindByIdAsync(userId.ToString()) is not { } user)
        {
            return Error.NotFound("auth.user_not_found", "El usuario no existe.");
        }

        var clean = Normalize(code);
        if (await users.GetAuthenticatorKeyAsync(user) is null
            || !await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, clean))
        {
            return InvalidCode;
        }

        await users.SetTwoFactorEnabledAsync(user, true);
        var recovery = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 8) ?? [];

        // Las demás sesiones se cierran: a partir de ahora cada inicio exige el código.
        await RevokeAllAsync(user.Id, clock.GetUtcNow(), ct);
        return Result<IReadOnlyList<string>>.Success(recovery.ToList());
    }

    public async Task<Result> DisableAsync(Guid userId, string code, CancellationToken ct)
    {
        if (await users.FindByIdAsync(userId.ToString()) is not { } user)
        {
            return Error.NotFound("auth.user_not_found", "El usuario no existe.");
        }

        if (!await users.GetTwoFactorEnabledAsync(user))
        {
            return Result.Success();
        }

        if (!await VerifyCodeAsync(user, code))
        {
            await users.AccessFailedAsync(user);
            return InvalidCode;
        }

        await users.SetTwoFactorEnabledAsync(user, false);
        await users.ResetAuthenticatorKeyAsync(user);
        return Result.Success();
    }

    /// <summary>Código de 6 dígitos de la app, o un código de recuperación (de un solo uso).</summary>
    private async Task<bool> VerifyCodeAsync(AppUser user, string code)
    {
        var clean = Normalize(code);
        if (clean.Length == 6 && clean.All(char.IsAsciiDigit))
        {
            return await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, clean);
        }

        return clean.Length is >= 8 and <= 20 && (await users.RedeemTwoFactorRecoveryCodeAsync(user, code.Trim())).Succeeded;
    }

    private static string Normalize(string code) => code.Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);

    /// <summary>Reto "{usuario}.{vence}.{firma}". Sin estado en el servidor; la firma usa una llave derivada de la de los tokens.</summary>
    private string CreateChallenge(AppUser user)
    {
        var expires = clock.GetUtcNow().Add(ChallengeLifetime).ToUnixTimeSeconds();
        var payload = $"{user.Id:N}.{expires}";
        return $"{payload}.{ChallengeSignature(payload)}";
    }

    private Guid? ReadChallenge(string challenge)
    {
        var parts = challenge.Split('.');
        if (parts.Length != 3 || !Guid.TryParseExact(parts[0], "N", out var userId) || !long.TryParse(parts[1], out var expires))
        {
            return null;
        }

        var expected = ChallengeSignature($"{parts[0]}.{parts[1]}");
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(parts[2])))
        {
            return null;
        }

        return clock.GetUtcNow().ToUnixTimeSeconds() <= expires ? userId : null;
    }

    private string ChallengeSignature(string payload)
    {
        var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(_jwt.SigningKey), 32, info: Encoding.UTF8.GetBytes("dessti-2fa-challenge-v1"));
        return Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(payload)));
    }

    /// <summary>Correo, cuenta activa, bloqueo, contraseña y empresa activa (en ese orden, sin revelar qué falló).</summary>
    private async Task<Result<AppUser>> CheckCredentialsAsync(string email, string password, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is null || !user.IsActive)
        {
            // Mensaje genérico: no revela si el correo existe.
            return InvalidCredentials;
        }

        if (await users.IsLockedOutAsync(user))
        {
            return await LockedOutErrorAsync(user);
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            return await FailedAttemptErrorAsync(user);
        }

        // La contraseña se valida primero para no revelar el estado de la empresa a quien no conoce las credenciales.
        if (await TenantAccessErrorAsync(user, ct) is { } tenantError)
        {
            return tenantError;
        }

        return user;
    }

    /// <summary>Cuenta bloqueada: indica cuántos minutos faltan y cómo desbloquearla antes.</summary>
    private async Task<Error> LockedOutErrorAsync(AppUser user)
    {
        var end = await users.GetLockoutEndDateAsync(user);
        var minutes = end is null ? users.Options.Lockout.DefaultLockoutTimeSpan.Minutes : Math.Max(1, (int)Math.Ceiling((end.Value - clock.GetUtcNow()).TotalMinutes));
        return Error.Unauthorized(
            "auth.locked_out",
            $"Cuenta bloqueada por intentos fallidos. Vuelve a intentar en {minutes} {(minutes == 1 ? "minuto" : "minutos")}, o pide a tu administrador que la desbloquee.");
    }

    /// <summary>
    /// Contraseña incorrecta: cuando quedan pocos intentos se avisa cuántos son, para que la persona no se bloquee sin
    /// darse cuenta. Si este fallo agotó los intentos, la respuesta ya es la del bloqueo.
    /// </summary>
    private async Task<Error> FailedAttemptErrorAsync(AppUser user)
    {
        if (await users.IsLockedOutAsync(user))
        {
            return await LockedOutErrorAsync(user);
        }

        var remaining = users.Options.Lockout.MaxFailedAccessAttempts - await users.GetAccessFailedCountAsync(user);
        if (remaining is < 1 or > 3)
        {
            return InvalidCredentials;
        }

        var lockMinutes = (int)users.Options.Lockout.DefaultLockoutTimeSpan.TotalMinutes;
        return Error.Unauthorized(
            "auth.invalid_credentials",
            $"Credenciales inválidas. Te {(remaining == 1 ? "queda 1 intento" : $"quedan {remaining} intentos")} antes de que la cuenta se bloquee por {lockMinutes} minutos.");
    }

    public async Task<Result<TokenPair>> RefreshAsync(string refreshToken, string? ipAddress, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var hash = Hash(refreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (stored is null)
        {
            return InvalidCredentials;
        }

        if (stored.RevokedAtUtc is not null)
        {
            // Reutilización de un token ya rotado: posible robo. Se revocan todas las sesiones del usuario.
            await RevokeAllAsync(stored.UserId, now, ct);
            return Error.Unauthorized("auth.token_reuse", "La sesión ya no es válida. Inicia sesión de nuevo.");
        }

        if (stored.ExpiresAtUtc <= now)
        {
            return Error.Unauthorized("auth.token_expired", "La sesión expiró. Inicia sesión de nuevo.");
        }

        var user = await users.FindByIdAsync(stored.UserId.ToString());
        if (user is null || !user.IsActive)
        {
            return InvalidCredentials;
        }

        if (await TenantAccessErrorAsync(user, ct) is { } tenantError)
        {
            return tenantError;
        }

        var pair = await IssueAsync(user, ipAddress, ct);
        stored.RevokedAtUtc = now;
        stored.ReplacedByHash = Hash(pair.Value.RefreshToken);
        await db.SaveChangesAsync(ct);
        return pair;
    }

    public async Task<Result> RevokeAsync(string refreshToken, string? ipAddress, CancellationToken ct)
    {
        var hash = Hash(refreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is { RevokedAtUtc: null })
        {
            stored.RevokedAtUtc = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
        }

        return Result.Success();
    }

    public async Task<Result<TokenPair>> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        string? ipAddress,
        CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive)
        {
            return InvalidCredentials;
        }

        if (currentPassword == newPassword)
        {
            return new Error("auth.password_same", "La nueva contraseña debe ser distinta a la actual.");
        }

        if (await users.IsLockedOutAsync(user))
        {
            return Error.Unauthorized("auth.locked_out", "Cuenta bloqueada temporalmente por intentos fallidos.");
        }

        if (!await users.CheckPasswordAsync(user, currentPassword))
        {
            await users.AccessFailedAsync(user);
            return new Error("auth.current_password_invalid", "La contraseña actual no es correcta.");
        }

        var changed = await users.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!changed.Succeeded)
        {
            return new Error("auth.password_weak", string.Join(" ", changed.Errors.Select(e => e.Description).Distinct()));
        }

        user.MustChangePassword = false;
        await users.UpdateAsync(user);
        await users.ResetAccessFailedCountAsync(user);

        // Se cierran todas las sesiones anteriores: si alguien más tenía la contraseña temporal, queda fuera.
        await RevokeAllAsync(user.Id, clock.GetUtcNow(), ct);
        return await IssueAsync(user, ipAddress, ct);
    }

    public async Task<Result> CanCreateUserAsync(string email, string password, CancellationToken ct)
    {
        var normalized = email.Trim().ToLowerInvariant();
        if (await users.FindByEmailAsync(normalized) is not null)
        {
            return Error.Conflict("auth.email_in_use", "Ya existe una cuenta de acceso con ese correo.");
        }

        var probe = new AppUser { UserName = normalized, Email = normalized };
        var errors = new List<string>();
        foreach (var validator in users.PasswordValidators)
        {
            var check = await validator.ValidateAsync(users, probe, password);
            if (!check.Succeeded)
            {
                errors.AddRange(check.Errors.Select(e => e.Description));
            }
        }

        return errors.Count == 0
            ? Result.Success()
            : new Error("auth.password_weak", string.Join(" ", errors.Distinct()));
    }

    public async Task<Result<Guid>> CreateUserAsync(NewUser newUser, CancellationToken ct)
    {
        if (!await roles.RoleExistsAsync(newUser.Role))
        {
            return new Error("auth.role_invalid", "El rol no existe.");
        }

        // Solo el super administrador vive fuera de una empresa.
        if ((newUser.TenantId is null) != (newUser.Role == Roles.SuperAdmin))
        {
            return new Error("auth.tenant_invalid", "La empresa del usuario no es válida para su rol.");
        }

        var user = new AppUser
        {
            Id = Guid.CreateVersion7(),
            UserName = newUser.Email.Trim().ToLowerInvariant(),
            Email = newUser.Email.Trim().ToLowerInvariant(),
            EmailConfirmed = true,
            TenantId = newUser.TenantId,
            EmployeeId = newUser.EmployeeId,
            MustChangePassword = newUser.MustChangePassword,
            CreatedAtUtc = clock.GetUtcNow(),
        };

        var created = await users.CreateAsync(user, newUser.Password);
        if (!created.Succeeded)
        {
            return new Error("auth.user_invalid", string.Join(" ", created.Errors.Select(e => e.Description)));
        }

        await users.AddToRoleAsync(user, newUser.Role);
        return user.Id;
    }

    private const int ResetTokenMinutes = 30;

    // Sin caracteres que se confundan al leer o escribir (0/O, 1/I/L).
    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int CodeLength = 8;

    private static string NewShortCode()
    {
        var chars = new char[CodeLength];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        }

        return new string(chars);
    }

    /// <summary>Los códigos cortos se escriben a mano: se ignoran guiones, espacios y mayúsculas. Los enlaces largos no se tocan.</summary>
    private static string NormalizeResetToken(string token)
    {
        var trimmed = token.Trim();
        return trimmed.Length <= 16 ? new string(trimmed.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant() : trimmed;
    }

    public async Task<PasswordResetRequest?> BeginPasswordResetAsync(string email, CancellationToken ct, bool shortCode = false)
    {
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is null || !user.IsActive || !await TenantIsActiveAsync(user, ct))
        {
            return null;
        }

        var now = clock.GetUtcNow();

        // Se invalidan los tokens anteriores del usuario: solo el más reciente sirve.
        var previous = await db.PasswordResetTokens.Where(t => t.UserId == user.Id && t.UsedAtUtc == null).ToListAsync(ct);
        foreach (var token in previous)
        {
            token.UsedAtUtc = now;
        }

        var raw = shortCode
            ? NewShortCode()
            : Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        db.PasswordResetTokens.Add(new PasswordResetToken
        {
            UserId = user.Id,
            TokenHash = Hash(raw),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(ResetTokenMinutes),
        });
        await db.SaveChangesAsync(ct);

        // La petición es anónima: nombre y empresa se leen acotados a la empresa del propio usuario.
        string? displayName = null;
        string? companyName = null;
        if (user.TenantId is { } userTenant)
        {
            companyName = await db.WithTenantScopeAsync(
                userTenant,
                () => db.Tenants.Where(t => t.Id == userTenant).Select(t => t.Name).FirstOrDefaultAsync(ct),
                ct);

            if (user.EmployeeId is { } employeeId)
            {
                displayName = await db.WithTenantScopeAsync(
                    userTenant,
                    () => db.Employees.Where(e => e.Id == employeeId).Select(e => e.FullName).FirstOrDefaultAsync(ct),
                    ct);
            }
        }

        return new PasswordResetRequest(user.Id, user.Email!, displayName, companyName, raw, ResetTokenMinutes);
    }

    public async Task<Result> ResetPasswordAsync(string token, string newPassword, string? ipAddress, CancellationToken ct)
    {
        var invalid = new Error("auth.reset_invalid", "El enlace o el código no es válido o ya venció. Solicita uno nuevo.");
        var now = clock.GetUtcNow();
        var hash = Hash(NormalizeResetToken(token));

        var stored = await db.PasswordResetTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is null || !stored.IsUsable(now))
        {
            return invalid;
        }

        var user = await users.FindByIdAsync(stored.UserId.ToString());
        if (user is null || !user.IsActive)
        {
            return invalid;
        }

        var result = await ReplacePasswordAsync(user, newPassword);
        if (!result.Succeeded)
        {
            return new Error("auth.password_weak", string.Join(" ", result.Errors.Select(e => e.Description).Distinct()));
        }

        stored.UsedAtUtc = now;
        user.MustChangePassword = false;
        await users.UpdateAsync(user);

        // Quien demuestra control del correo recupera el acceso: se levanta cualquier bloqueo por intentos fallidos.
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);

        // Un restablecimiento cierra todas las sesiones abiertas: si la cuenta estaba comprometida, queda fuera.
        await RevokeAllAsync(user.Id, now, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task SetEmployeeAccessAsync(Guid employeeId, bool active, CancellationToken ct)
    {
        var linked = await db.Users.Where(u => u.EmployeeId == employeeId).ToListAsync(ct);
        if (linked.Count == 0)
        {
            return;
        }

        var now = clock.GetUtcNow();
        foreach (var user in linked)
        {
            user.IsActive = active;
            user.SecurityStamp = Guid.NewGuid().ToString();
        }

        if (!active)
        {
            var ids = linked.Select(u => u.Id).ToList();
            var sessions = await db.RefreshTokens.Where(t => ids.Contains(t.UserId) && t.RevokedAtUtc == null).ToListAsync(ct);
            foreach (var session in sessions)
            {
                session.RevokedAtUtc = now;
            }
        }
    }

    private static readonly string[] TenantRoles = [Roles.Admin, Roles.Supervisor, Roles.Employee];

    private static string EffectiveRole(IEnumerable<string> assigned)
    {
        var set = assigned.ToHashSet(StringComparer.Ordinal);
        return TenantRoles.FirstOrDefault(set.Contains) ?? Roles.Employee;
    }

    public async Task<IReadOnlyDictionary<Guid, EmployeeAccount>> GetEmployeeAccountsAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken ct)
    {
        if (employeeIds.Count == 0)
        {
            return new Dictionary<Guid, EmployeeAccount>();
        }

        var tenantId = db.CurrentTenantId;
        var now = clock.GetUtcNow();
        var rows = await (
                from u in db.Users
                where u.TenantId == tenantId && u.EmployeeId != null && employeeIds.Contains(u.EmployeeId.Value)
                join ur in db.UserRoles on u.Id equals ur.UserId into userRoles
                from ur in userRoles.DefaultIfEmpty()
                join r in db.Roles on ur.RoleId equals r.Id into roleNames
                from r in roleNames.DefaultIfEmpty()
                select new { EmployeeId = u.EmployeeId!.Value, u.Id, u.IsActive, u.MustChangePassword, u.LockoutEnd, Role = r != null ? r.Name : null })
            .AsNoTracking()
            .ToListAsync(ct);

        return rows
            .GroupBy(x => x.EmployeeId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var first = g.First();
                    return new EmployeeAccount(
                        first.Id,
                        EffectiveRole(g.Select(x => x.Role).OfType<string>()),
                        first.IsActive,
                        first.MustChangePassword,
                        first.LockoutEnd is { } end && end > now);
                });
    }

    public async Task<Result> UnlockEmployeeAsync(Guid employeeId, CancellationToken ct)
    {
        var user = await FindEmployeeUserAsync(employeeId, ct);
        if (user is null)
        {
            return Error.NotFound("auth.account_not_found", "El empleado aún no tiene cuenta de acceso.");
        }

        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        return Result.Success();
    }

    public async Task<Result> SetEmployeeRoleAsync(Guid employeeId, string role, CancellationToken ct)
    {
        if (!TenantRoles.Contains(role, StringComparer.Ordinal))
        {
            return new Error("auth.role_invalid", "El rol no es válido para una empresa.");
        }

        var user = await FindEmployeeUserAsync(employeeId, ct);
        if (user is null)
        {
            return Error.NotFound("auth.account_not_found", "El empleado aún no tiene cuenta de acceso. Dale acceso primero.");
        }

        var current = await users.GetRolesAsync(user);
        if (EffectiveRole(current) == role)
        {
            return Result.Success();
        }

        // Nunca puede quedar una empresa sin administrador activo.
        if (current.Contains(Roles.Admin) && role != Roles.Admin && await OtherActiveAdminsAsync(user, ct) == 0)
        {
            return Error.Conflict("auth.last_admin", "Es el único administrador de la empresa. Nombra a otro administrador antes de cambiar su rol.");
        }

        var removed = await users.RemoveFromRolesAsync(user, current.Where(r => TenantRoles.Contains(r, StringComparer.Ordinal)));
        if (!removed.Succeeded)
        {
            return new Error("auth.role_change_failed", "No se pudo cambiar el rol.");
        }

        var added = await users.AddToRoleAsync(user, role);
        if (!added.Succeeded)
        {
            return new Error("auth.role_change_failed", "No se pudo cambiar el rol.");
        }

        await users.UpdateSecurityStampAsync(user);
        await RevokeAllAsync(user.Id, clock.GetUtcNow(), ct);
        return Result.Success();
    }

    public async Task<Result> SetTemporaryPasswordAsync(Guid employeeId, string temporaryPassword, CancellationToken ct)
    {
        var user = await FindEmployeeUserAsync(employeeId, ct);
        if (user is null)
        {
            return Error.NotFound("auth.account_not_found", "El empleado aún no tiene cuenta de acceso.");
        }

        return await ApplyTemporaryPasswordAsync(user, temporaryPassword, ct);
    }

    /// <summary>
    /// Contraseña temporal para una cuenta concreta (la usa el super administrador con los administradores de las
    /// empresas, que pueden no tener ficha de empleado). Quien llama ya verificó el permiso y la empresa.
    /// </summary>
    public async Task<Result> SetTemporaryPasswordForUserAsync(Guid userId, string temporaryPassword, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return Error.NotFound("auth.account_not_found", "La cuenta no existe.");
        }

        return await ApplyTemporaryPasswordAsync(user, temporaryPassword, ct);
    }

    private async Task<Result> ApplyTemporaryPasswordAsync(AppUser user, string temporaryPassword, CancellationToken ct)
    {
        var reset = await ReplacePasswordAsync(user, temporaryPassword);
        if (!reset.Succeeded)
        {
            return new Error("auth.password_weak", string.Join(" ", reset.Errors.Select(e => e.Description).Distinct()));
        }

        user.MustChangePassword = true;
        await users.UpdateAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        await RevokeAllAsync(user.Id, clock.GetUtcNow(), ct);
        return Result.Success();
    }

    /// <summary>
    /// Cambia la contraseña sin pasar por el token de Identity (<c>GeneratePasswordResetTokenAsync</c>): ese token exige
    /// un proveedor de tokens por defecto que esta aplicación no registra (usa su propia tabla de enlaces), y sin él
    /// lanzaba una excepción. Aquí se aplican las mismas reglas de contraseña, se guarda el nuevo hash y se renueva el
    /// sello de seguridad, igual que lo hace Identity.
    /// </summary>
    private async Task<IdentityResult> ReplacePasswordAsync(AppUser user, string newPassword)
    {
        foreach (var validator in users.PasswordValidators)
        {
            var validation = await validator.ValidateAsync(users, user, newPassword);
            if (!validation.Succeeded)
            {
                return validation;
            }
        }

        user.PasswordHash = users.PasswordHasher.HashPassword(user, newPassword);
        user.SecurityStamp = Guid.NewGuid().ToString();
        return await users.UpdateAsync(user);
    }

    private Task<AppUser?> FindEmployeeUserAsync(Guid employeeId, CancellationToken ct)
    {
        var tenantId = db.CurrentTenantId;
        return db.Users.FirstOrDefaultAsync(u => u.EmployeeId == employeeId && u.TenantId == tenantId, ct);
    }

    private async Task<int> OtherActiveAdminsAsync(AppUser user, CancellationToken ct)
    {
        var adminRoleId = await db.Roles.Where(r => r.Name == Roles.Admin).Select(r => r.Id).FirstOrDefaultAsync(ct);
        return await (
            from u in db.Users
            join ur in db.UserRoles on u.Id equals ur.UserId
            where ur.RoleId == adminRoleId && u.TenantId == user.TenantId && u.IsActive && u.Id != user.Id
            select u.Id).CountAsync(ct);
    }

    // El login ocurre sin empresa activa: la consulta se acota a la empresa del propio usuario (mínimo privilegio).
    private async Task<bool> TenantIsActiveAsync(AppUser user, CancellationToken ct) =>
        user.TenantId is not { } tenantId
        || await db.WithTenantScopeAsync(tenantId, () => db.Tenants.AnyAsync(t => t.Id == tenantId && t.IsActive, ct), ct);

    private static readonly Error SubscriptionExpired = Error.Unauthorized(
        "auth.subscription_expired",
        "La suscripción de tu empresa venció. Contacta a tu administrador o a Dess-TI para que se valide el pago y se reactive.");

    /// <summary>
    /// Por qué una cuenta de empresa no puede entrar: empresa suspendida o suscripción vencida (pasada la tolerancia).
    /// Null si puede entrar. El super administrador (sin empresa) nunca se bloquea.
    /// </summary>
    private async Task<Error?> TenantAccessErrorAsync(AppUser user, CancellationToken ct)
    {
        if (user.TenantId is not { } tenantId)
        {
            return null;
        }

        var tenant = await LoadTenantAsync(tenantId, ct);
        if (tenant is null || !tenant.IsActive)
        {
            return TenantSuspended;
        }

        var now = clock.GetUtcNow();
        if (tenant.SubscriptionStateOn(tenant.LocalToday(now)) == SubscriptionState.Expired)
        {
            return SubscriptionExpired;
        }

        // Empresa de un grupo: la suspensión y la suscripción del grupo (que es quien paga) también aplican.
        if (tenant.ParentTenantId is { } parentId)
        {
            var group = await LoadTenantAsync(parentId, ct);
            if (group is null || !group.IsActive)
            {
                return TenantSuspended;
            }

            if (group.SubscriptionStateOn(group.LocalToday(now)) == SubscriptionState.Expired)
            {
                return SubscriptionExpired;
            }
        }

        return null;
    }

    private Task<Tenant?> LoadTenantAsync(Guid tenantId, CancellationToken ct) =>
        db.WithTenantScopeAsync(tenantId, () => db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct), ct);

    /// <summary>
    /// Empresa con la que se emite el token. Para un administrador de grupo es la empresa elegida, si sigue
    /// perteneciendo a su grupo y está activa; si no, la vista del grupo. Para los demás, su propia empresa.
    /// </summary>
    private async Task<Guid?> EffectiveTenantAsync(AppUser user, IList<string> userRoles, CancellationToken ct)
    {
        if (user.TenantId is not { } own || user.ActiveTenantId is not { } active || active == own || !userRoles.Contains(Roles.GroupAdmin))
        {
            return user.TenantId;
        }

        var company = await LoadTenantAsync(active, ct);
        return company is { IsActive: true } && company.ParentTenantId == own ? active : own;
    }

    public async Task<Result<TokenPair>> SwitchCompanyAsync(Guid userId, Guid? tenantId, string? ipAddress, CancellationToken ct)
    {
        if (await users.FindByIdAsync(userId.ToString()) is not { IsActive: true } user || user.TenantId is not { } groupId)
        {
            return InvalidCredentials;
        }

        if (!await users.IsInRoleAsync(user, Roles.GroupAdmin))
        {
            return Error.Forbidden("group.not_admin", "Tu cuenta no administra un grupo de empresas.");
        }

        if (tenantId is { } target && target != groupId)
        {
            var company = await LoadTenantAsync(target, ct);
            if (company is null || company.ParentTenantId != groupId)
            {
                return Error.NotFound("group.company_not_found", "La empresa no pertenece a tu grupo.");
            }

            if (!company.IsActive)
            {
                return Error.Conflict("group.company_suspended", "La empresa está suspendida. Reactívala desde el panel del grupo.");
            }

            user.ActiveTenantId = target;
        }
        else
        {
            user.ActiveTenantId = null;
        }

        await users.UpdateAsync(user);
        return await IssueAsync(user, ipAddress, ct);
    }

    private async Task<Result<TokenPair>> IssueAsync(AppUser user, string? ipAddress, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var userRoles = await users.GetRolesAsync(user);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new(JwtRegisteredClaimNames.Jti, Guid.CreateVersion7().ToString()),
        };
        if (await EffectiveTenantAsync(user, userRoles, ct) is { } tenantId)
        {
            claims.Add(new Claim(AppClaims.TenantId, tenantId.ToString()));
        }

        if (userRoles.Contains(Roles.GroupAdmin) && user.TenantId is { } groupId)
        {
            claims.Add(new Claim(AppClaims.GroupId, groupId.ToString()));
        }

        if (user.EmployeeId is { } employeeId)
        {
            claims.Add(new Claim(AppClaims.EmployeeId, employeeId.ToString()));
        }

        if (user.MustChangePassword)
        {
            claims.Add(new Claim(AppClaims.PasswordChangeRequired, "1"));
        }

        claims.AddRange(userRoles.Select(r => new Claim("role", r)));

        var accessExpires = now.AddMinutes(_jwt.AccessTokenMinutes);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.SigningKey));
        var jwt = new JwtSecurityToken(
            _jwt.Issuer,
            _jwt.Audience,
            claims,
            notBefore: now.UtcDateTime,
            expires: accessExpires.UtcDateTime,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        var refresh = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        var refreshExpires = now.AddDays(_jwt.RefreshTokenDays);
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = Hash(refresh),
            CreatedAtUtc = now,
            ExpiresAtUtc = refreshExpires,
            CreatedByIp = ipAddress,
        });
        await db.SaveChangesAsync(ct);

        return new TokenPair(new JwtSecurityTokenHandler().WriteToken(jwt), accessExpires, refresh, refreshExpires);
    }

    private async Task RevokeAllAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        var active = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAtUtc == null).ToListAsync(ct);
        foreach (var token in active)
        {
            token.RevokedAtUtc = now;
        }

        await db.SaveChangesAsync(ct);
    }

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
