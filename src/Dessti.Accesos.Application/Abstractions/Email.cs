namespace Dessti.Accesos.Application.Abstractions;

public sealed record EmailMessage(string ToEmail, string ToName, string Subject, string HtmlBody, string TextBody);

/// <summary>
/// Envío de correo. Las implementaciones no deben lanzar excepciones hacia el llamador:
/// un correo que falla no debe tumbar la operación de negocio que lo originó.
/// </summary>
public interface IEmailSender
{
    Task<bool> SendAsync(EmailMessage message, CancellationToken ct);
}

/// <summary>Construye URLs absolutas hacia el frontend. La base se configura por entorno.</summary>
public interface IAppUrlProvider
{
    string LoginUrl();
    string PasswordResetUrl(string token);

    /// <summary>URL absoluta de una ruta del frontend (por ejemplo "/incidencias").</summary>
    string PageUrl(string path);
}

/// <summary>
/// Construye los correos de la plataforma con una plantilla común y la marca de la empresa.
/// <c>customText</c> es el mensaje propio de la empresa (texto plano); si es null se usa el estándar.
/// </summary>
public interface IEmailComposer
{
    EmailMessage Welcome(string toEmail, string toName, string companyName, string temporaryPassword, string loginUrl, string? customText = null);
    EmailMessage PasswordReset(string toEmail, string toName, string companyName, string resetUrl, int expiresMinutes);
    EmailMessage TemporaryPasswordIssued(string toEmail, string toName, string companyName, string temporaryPassword, string loginUrl, string? customText = null);
    EmailMessage AccessSuspended(string toEmail, string toName, string companyName, string? customText = null);

    /// <summary>
    /// Aviso con la plantilla común (incidencias, recordatorios, resúmenes). Todo el texto se escapa; las filas de
    /// <paramref name="facts"/> se muestran como tabla de dos columnas.
    /// </summary>
    EmailMessage Notice(
        string toEmail,
        string toName,
        string subject,
        string heading,
        IReadOnlyList<string> paragraphs,
        IReadOnlyList<(string Label, string Value)>? facts = null,
        string? buttonLabel = null,
        string? buttonUrl = null);
}
