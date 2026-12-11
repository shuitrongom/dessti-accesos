using Microsoft.AspNetCore.Identity;

namespace Dessti.Accesos.Infrastructure.Identity;

public sealed class AppUser : IdentityUser<Guid>
{
    /// <summary>Empresa del usuario. Null únicamente para el super administrador de la plataforma.</summary>
    public Guid? TenantId { get; set; }
    public Guid? EmployeeId { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Solo para administradores de grupo: empresa del grupo en la que está trabajando. Null = vista del grupo.
    /// Se valida en cada emisión de token (debe pertenecer a su grupo).
    /// </summary>
    public Guid? ActiveTenantId { get; set; }

    /// <summary>La contraseña actual es temporal: debe cambiarla antes de usar el sistema.</summary>
    public bool MustChangePassword { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
}

/// <summary>Token de refresco. Solo se guarda su hash: si se filtra la base, los tokens no son utilizables.</summary>
public sealed class RefreshToken
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public string? ReplacedByHash { get; set; }
    public string? CreatedByIp { get; set; }

    public bool IsActive(DateTimeOffset nowUtc) => RevokedAtUtc is null && ExpiresAtUtc > nowUtc;
}

/// <summary>Token de restablecimiento de contraseña. De un solo uso; solo se guarda su hash.</summary>
public sealed class PasswordResetToken
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? UsedAtUtc { get; set; }

    public bool IsUsable(DateTimeOffset nowUtc) => UsedAtUtc is null && ExpiresAtUtc > nowUtc;
}
