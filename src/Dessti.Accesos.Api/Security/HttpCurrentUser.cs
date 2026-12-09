using System.Security.Claims;
using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Infrastructure.Identity;

namespace Dessti.Accesos.Api.Security;

/// <summary>Usuario de la petición actual, leído únicamente de los claims del token ya validado.</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public Guid? UserId => ParseGuid(Principal?.FindFirstValue("sub"));

    public Guid TenantId => ParseGuid(Principal?.FindFirstValue(AppClaims.TenantId)) ?? Guid.Empty;

    public Guid? EmployeeId => ParseGuid(Principal?.FindFirstValue(AppClaims.EmployeeId));

    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public string? UserAgent => accessor.HttpContext?.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua : null;

    public bool IsInRole(string role) => Principal?.IsInRole(role) ?? false;

    private static Guid? ParseGuid(string? value) => Guid.TryParse(value, out var id) ? id : null;
}
