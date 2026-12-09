using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Application.Access;

public sealed record KioskDto(Guid Id, string Name, Guid? WorkSiteId, string? SiteName, bool IsActive, DateTimeOffset CreatedAtUtc, DateTimeOffset? LastSeenUtc);

/// <param name="PairingUrl">Enlace que se abre una sola vez en la tableta para vincularla. No se vuelve a mostrar.</param>
public sealed record KioskPairingDto(KioskDto Kiosk, string PairingUrl);

public sealed record CreateKioskCommand(string Name, Guid? WorkSiteId);

/// <summary>Lo que muestra la tableta: el código vigente y las confirmaciones recientes.</summary>
public sealed record KioskDisplayDto(
    string KioskName,
    string? SiteName,
    string CompanyName,
    string PrimaryColor,
    string AccentColor,
    string CheckUrl,
    DateTimeOffset ExpiresAtUtc,
    int SlotSeconds,
    IReadOnlyList<KioskRecentDto> Recent);

public sealed record KioskRecentDto(string FirstName, AccessKind Kind, DateTimeOffset OccurredAtUtc);

/// <summary>Resultado de abrir el enlace del QR en el celular del empleado.</summary>
public sealed record KioskCheckDto(bool Valid, string? KioskName, string? SiteName);

/// <summary>Consulta de la tableta, autenticada solo con su token (sin usuario). Vive en infraestructura porque debe acotar la base a la empresa del token.</summary>
public interface IKioskDisplayService
{
    Task<Result<KioskDisplayDto>> DisplayAsync(string deviceToken, CancellationToken ct);
}

public sealed class KioskHandlers(
    IKioskRepository kiosks,
    IWorkSiteRepository workSites,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    IAppUrlProvider urls,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<KioskDto>> ListAsync(CancellationToken ct)
    {
        var sites = (await workSites.ListAsync(ct)).ToDictionary(s => s.Id, s => s.Name);
        return (await kiosks.ListAsync(ct)).Select(k => ToDto(k, sites)).ToList();
    }

    public async Task<Result<KioskPairingDto>> CreateAsync(CreateKioskCommand command, CancellationToken ct)
    {
        if (command.WorkSiteId is { } siteId && await workSites.GetAsync(siteId, ct) is null)
        {
            return Error.NotFound("site.not_found", "La sede no existe.");
        }

        var created = Kiosk.Create(currentUser.TenantId, command.Name, command.WorkSiteId, clock.GetUtcNow());
        if (created.IsFailure)
        {
            return created.Error!;
        }

        var (kiosk, token) = created.Value;
        kiosks.Add(kiosk);
        await unitOfWork.SaveChangesAsync(ct);
        var sites = (await workSites.ListAsync(ct)).ToDictionary(s => s.Id, s => s.Name);
        return new KioskPairingDto(ToDto(kiosk, sites), PairingUrl(token));
    }

    /// <summary>Nuevo enlace de vinculación (si se perdió la tableta o hay que cambiarla); el anterior deja de funcionar.</summary>
    public async Task<Result<KioskPairingDto>> RepairAsync(Guid id, CancellationToken ct)
    {
        var kiosk = await kiosks.GetAsync(id, ct);
        if (kiosk is null)
        {
            return Error.NotFound("kiosk.not_found", "El kiosco no existe.");
        }

        var token = kiosk.RotateDeviceToken();
        await unitOfWork.SaveChangesAsync(ct);
        var sites = (await workSites.ListAsync(ct)).ToDictionary(s => s.Id, s => s.Name);
        return new KioskPairingDto(ToDto(kiosk, sites), PairingUrl(token));
    }

    public async Task<Result<KioskDto>> SetActiveAsync(Guid id, bool active, CancellationToken ct)
    {
        var kiosk = await kiosks.GetAsync(id, ct);
        if (kiosk is null)
        {
            return Error.NotFound("kiosk.not_found", "El kiosco no existe.");
        }

        if (active)
        {
            kiosk.Activate();
        }
        else
        {
            kiosk.Deactivate();
        }

        await unitOfWork.SaveChangesAsync(ct);
        var sites = (await workSites.ListAsync(ct)).ToDictionary(s => s.Id, s => s.Name);
        return ToDto(kiosk, sites);
    }

    /// <summary>Valida el código que el empleado escaneó, para mostrarle en qué kiosco va a registrar.</summary>
    public async Task<KioskCheckDto> CheckAsync(string? code, CancellationToken ct)
    {
        var kiosk = Kiosk.KioskIdOf(code) is { } id ? await kiosks.GetAsync(id, ct) : null;
        if (kiosk is null || !kiosk.IsActive || code is null || !kiosk.Accepts(code, clock.GetUtcNow()))
        {
            return new KioskCheckDto(false, kiosk?.Name, null);
        }

        var site = kiosk.WorkSiteId is { } siteId ? await workSites.GetAsync(siteId, ct) : null;
        return new KioskCheckDto(true, kiosk.Name, site?.Name);
    }

    private string PairingUrl(string token) => urls.PageUrl($"/kiosco#t={Uri.EscapeDataString(token)}");

    private static KioskDto ToDto(Kiosk k, IReadOnlyDictionary<Guid, string> sites) =>
        new(k.Id, k.Name, k.WorkSiteId, k.WorkSiteId is { } s ? sites.GetValueOrDefault(s) : null, k.IsActive, k.CreatedAtUtc, k.LastSeenUtc);
}
