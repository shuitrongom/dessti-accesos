using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Tenants;
using FluentValidation;

namespace Dessti.Accesos.Application.Branding;

/// <param name="LogoVersion">Marca de versión del logo para invalidar caché; null si no hay logo.</param>
public sealed record BrandingDto(string CompanyName, string PrimaryColor, string AccentColor, string? LogoVersion);

public sealed record UpdateBrandingCommand(string PrimaryColor, string AccentColor);

public sealed record LogoFile(byte[] Content, string ContentType, string ETag);

/// <summary>Seguridad del registro y avisos automáticos de la empresa.</summary>
public sealed record SecuritySettingsDto(int MaxGpsAccuracyMeters, bool RequireApprovedDevices, bool SendCheckInReminders, bool SendWeeklySummary);

/// <summary>Mensajes propios de la empresa en los correos; null usa el texto estándar.</summary>
public sealed record SubscriptionInfoDto(DateOnly? EndsOn, SubscriptionState State, int? DaysLeft, int GraceDays);

public sealed record EmailTextsDto(string? Welcome, string? PasswordIssued, string? AccessSuspended);

public sealed class EmailTextsValidator : AbstractValidator<EmailTextsDto>
{
    public EmailTextsValidator()
    {
        RuleFor(x => x.Welcome).MaximumLength(Tenant.MaxEmailTextLength);
        RuleFor(x => x.PasswordIssued).MaximumLength(Tenant.MaxEmailTextLength);
        RuleFor(x => x.AccessSuspended).MaximumLength(Tenant.MaxEmailTextLength);
    }
}

public sealed class UpdateBrandingValidator : AbstractValidator<UpdateBrandingCommand>
{
    public UpdateBrandingValidator()
    {
        RuleFor(x => x.PrimaryColor).Must(BrandColors.IsHex).WithMessage("Usa el formato #RRGGBB.");
        RuleFor(x => x.AccentColor).Must(BrandColors.IsHex).WithMessage("Usa el formato #RRGGBB.");
    }
}

/// <summary>Identidad visual de la empresa activa: colores y logo. Se aplica a la interfaz y a los reportes.</summary>
public sealed class BrandingHandlers(
    ITenantRepository tenants,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    private static readonly Error NotFound = Error.NotFound("tenant.not_found", "La empresa no existe.");

    public async Task<Result<BrandingDto>> GetAsync(CancellationToken ct)
    {
        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        return tenant is null ? NotFound : ToDto(tenant);
    }

    /// <summary>Vigencia de la suscripción de la empresa del usuario (para avisar con tiempo a los administradores).</summary>
    public async Task<Result<SubscriptionInfoDto>> GetSubscriptionAsync(CancellationToken ct)
    {
        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        if (tenant is null)
        {
            return NotFound;
        }

        var today = tenant.LocalToday(clock.GetUtcNow());
        return new SubscriptionInfoDto(tenant.SubscriptionEndsOn, tenant.SubscriptionStateOn(today), tenant.SubscriptionDaysLeft(today), Tenant.SubscriptionGraceDays);
    }

    public async Task<Result<BrandingDto>> UpdateColorsAsync(UpdateBrandingCommand command, CancellationToken ct)
    {
        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        if (tenant is null)
        {
            return NotFound;
        }

        var updated = tenant.UpdateBranding(command.PrimaryColor, command.AccentColor);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(tenant);
    }

    public async Task<Result<BrandingDto>> UploadLogoAsync(byte[] content, CancellationToken ct)
    {
        if (content.Length == 0)
        {
            return new Error("logo.empty", "El archivo está vacío.");
        }

        if (content.Length > TenantLogo.MaxBytes)
        {
            return new Error("logo.too_large", $"El logo debe pesar como máximo {TenantLogo.MaxBytes / 1024} KB.");
        }

        var contentType = TenantLogo.DetectImageType(content);
        if (contentType is null)
        {
            return new Error("logo.invalid_format", "El logo debe ser una imagen PNG, JPEG o WebP.");
        }

        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        if (tenant is null)
        {
            return NotFound;
        }

        var now = clock.GetUtcNow();
        var existing = await tenants.GetLogoAsync(tenant.Id, ct);
        if (existing is null)
        {
            tenants.AddLogo(TenantLogo.Create(tenant.Id, contentType, content, now));
        }
        else
        {
            existing.Replace(contentType, content, now);
        }

        tenant.MarkLogoUpdated(now);
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(tenant);
    }

    public async Task<Result<BrandingDto>> RemoveLogoAsync(CancellationToken ct)
    {
        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        if (tenant is null)
        {
            return NotFound;
        }

        if (await tenants.GetLogoAsync(tenant.Id, ct) is { } existing)
        {
            tenants.RemoveLogo(existing);
        }

        tenant.ClearLogo();
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(tenant);
    }

    public async Task<LogoFile?> GetLogoAsync(CancellationToken ct)
    {
        var logo = await tenants.GetLogoAsync(currentUser.TenantId, ct);
        return logo is null ? null : new LogoFile(logo.Content, logo.ContentType, Version(logo.UpdatedAtUtc));
    }

    public async Task<Result<EmailTextsDto>> GetEmailTextsAsync(CancellationToken ct)
    {
        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        return tenant is null ? NotFound : ToEmailDto(tenant);
    }

    public async Task<Result<EmailTextsDto>> UpdateEmailTextsAsync(EmailTextsDto command, CancellationToken ct)
    {
        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        if (tenant is null)
        {
            return NotFound;
        }

        var updated = tenant.UpdateEmailTexts(command.Welcome, command.PasswordIssued, command.AccessSuspended);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        await unitOfWork.SaveChangesAsync(ct);
        return ToEmailDto(tenant);
    }

    public async Task<Result<SecuritySettingsDto>> GetSecurityAsync(CancellationToken ct)
    {
        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        return tenant is null ? NotFound : ToSecurityDto(tenant);
    }

    public async Task<Result<SecuritySettingsDto>> UpdateSecurityAsync(SecuritySettingsDto command, CancellationToken ct)
    {
        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        if (tenant is null)
        {
            return NotFound;
        }

        var updated = tenant.UpdateSecuritySettings(
            command.MaxGpsAccuracyMeters, command.RequireApprovedDevices, command.SendCheckInReminders, command.SendWeeklySummary);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        await unitOfWork.SaveChangesAsync(ct);
        return ToSecurityDto(tenant);
    }

    private static SecuritySettingsDto ToSecurityDto(Tenant t) =>
        new(t.MaxGpsAccuracyMeters, t.RequireApprovedDevices, t.SendCheckInReminders, t.SendWeeklySummary);

    private static EmailTextsDto ToEmailDto(Tenant tenant) =>
        new(tenant.WelcomeEmailText, tenant.PasswordEmailText, tenant.AccessSuspendedEmailText);

    private static BrandingDto ToDto(Tenant tenant) => new(
        tenant.Name,
        tenant.PrimaryColor,
        tenant.AccentColor,
        tenant.LogoUpdatedAtUtc is { } updated ? Version(updated) : null);

    private static string Version(DateTimeOffset updated) => updated.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
}
