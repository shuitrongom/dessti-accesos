using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Platform;

public enum AnnouncementSeverity
{
    Info = 1,
    Warning = 2,
    Maintenance = 3,
}

/// <summary>
/// Mensaje de Dess-Ti para los usuarios de las empresas (mantenimiento, novedades, avisos). Puede ir a todas
/// las empresas o a una sola, y se muestra solo dentro de su ventana de vigencia.
/// </summary>
public sealed class Announcement : Entity
{
    public const int MaxTitleLength = 120;
    public const int MaxMessageLength = 1000;

    private Announcement()
    {
        Title = string.Empty;
        Message = string.Empty;
    }

    public string Title { get; private set; }
    public string Message { get; private set; }
    public AnnouncementSeverity Severity { get; private set; }

    /// <summary>Empresa destinataria; null = todas.</summary>
    public Guid? TenantId { get; private set; }

    public DateTimeOffset StartsAtUtc { get; private set; }
    public DateTimeOffset? EndsAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? ArchivedAtUtc { get; private set; }

    public static Result<Announcement> Create(
        string title,
        string message,
        AnnouncementSeverity severity,
        Guid? tenantId,
        DateTimeOffset? startsAtUtc,
        DateTimeOffset? endsAtUtc,
        Guid? createdByUserId,
        DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > MaxTitleLength)
        {
            return new Error("announcement.title_invalid", $"El título es obligatorio y admite {MaxTitleLength} caracteres.");
        }

        if (string.IsNullOrWhiteSpace(message) || message.Trim().Length > MaxMessageLength)
        {
            return new Error("announcement.message_invalid", $"El mensaje es obligatorio y admite {MaxMessageLength} caracteres.");
        }

        if (!Enum.IsDefined(severity))
        {
            return new Error("announcement.severity_invalid", "El tipo de anuncio no es válido.");
        }

        var starts = startsAtUtc ?? nowUtc;
        if (endsAtUtc is { } ends && ends <= starts)
        {
            return new Error("announcement.window_invalid", "El anuncio debe terminar después de empezar.");
        }

        if (endsAtUtc is { } end && end <= nowUtc)
        {
            return new Error("announcement.window_past", "La fecha de fin ya pasó: el anuncio no se vería.");
        }

        return new Announcement
        {
            Title = title.Trim(),
            Message = message.Trim(),
            Severity = severity,
            TenantId = tenantId,
            StartsAtUtc = starts,
            EndsAtUtc = endsAtUtc,
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = nowUtc,
        };
    }

    public bool IsVisible(DateTimeOffset nowUtc) =>
        ArchivedAtUtc is null && StartsAtUtc <= nowUtc && (EndsAtUtc is null || EndsAtUtc > nowUtc);

    /// <summary>Retira el anuncio; queda en el historial.</summary>
    public void Archive(DateTimeOffset nowUtc) => ArchivedAtUtc ??= nowUtc;
}
