using System.Net;
using Dessti.Accesos.Application.Abstractions;

namespace Dessti.Accesos.Infrastructure.Email;

/// <summary>Plantilla HTML común para los correos, con una versión en texto plano de respaldo.</summary>
internal sealed class EmailComposer : IEmailComposer
{
    public EmailMessage AccessSuspended(string toEmail, string toName, string companyName, string? customText = null)
    {
        const string subject = "Tu acceso fue dado de baja — Dessti Accesos";
        var greeting = string.IsNullOrWhiteSpace(toName) ? "Hola" : $"Hola {toName}";
        var intro = customText is not null
            ? Paragraphs(customText)
            : $"<p>Te informamos que tu acceso para el registro de asistencia en <strong>{E(companyName)}</strong> fue dado de baja. Si necesitas volver a registrar, comunícate con tu jefe directo.</p>";
        var body = $"<p>{E(greeting)},</p>{intro}";
        var text = $"{greeting},\n\n{customText ?? $"Tu acceso para el registro de asistencia en {companyName} fue dado de baja. Si necesitas volver a registrar, comunícate con tu jefe directo."}";
        return Build(toEmail, toName, subject, "Acceso dado de baja", body, null, null, text);
    }

    public EmailMessage Notice(
        string toEmail,
        string toName,
        string subject,
        string heading,
        IReadOnlyList<string> paragraphs,
        IReadOnlyList<(string Label, string Value)>? facts = null,
        string? buttonLabel = null,
        string? buttonUrl = null)
    {
        var greeting = string.IsNullOrWhiteSpace(toName) ? "Hola" : $"Hola {toName}";
        // Un dato llamado "Código" (verificación) se muestra en grande y centrado, para leerlo y copiarlo sin esfuerzo.
        var code = facts?.FirstOrDefault(f => f.Label == "Código").Value;
        if (code is not null)
        {
            facts = facts!.Where(f => f.Label != "Código").ToList();
        }

        var codeBox = code is null
            ? string.Empty
            : $"""
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="margin:20px 0;border-collapse:separate">
                <tr><td align="center" bgcolor="#eef2ff" style="background:#eef2ff;border:2px solid #1e3a8a;border-radius:12px;padding:18px 12px">
                  <div style="font-size:12px;letter-spacing:2px;text-transform:uppercase;color:#475569;margin-bottom:6px">Tu código</div>
                  <div style="font-family:'Courier New',Consolas,monospace;font-size:34px;line-height:40px;font-weight:700;letter-spacing:6px;color:#1e3a8a">{E(code)}</div>
                </td></tr>
              </table>
              """;
        var rows = facts is { Count: > 0 }
            ? "<table role=\"presentation\" style=\"margin:16px 0;border-collapse:collapse\">" +
              string.Concat(facts.Select(f =>
                  $"<tr><td style=\"padding:6px 0;color:#6B7A93\">{E(f.Label)}</td><td style=\"padding:6px 0 6px 16px;font-weight:600\">{E(f.Value)}</td></tr>")) +
              "</table>"
            : string.Empty;
        var paragraphHtml = string.Concat(paragraphs.Select(p => $"<p>{E(p)}</p>"));
        var body = code is null
            ? $"<p>{E(greeting)},</p>{paragraphHtml}{rows}"
            : $"<p>{E(greeting)},</p><p>{E(paragraphs.Count > 0 ? paragraphs[0] : string.Empty)}</p>{codeBox}{string.Concat(paragraphs.Skip(1).Select(p => $"<p style=\"font-size:14px;color:#475569\">{E(p)}</p>"))}{rows}";
        var text = $"{greeting},\n\n{string.Join("\n\n", paragraphs)}" +
                   (code is not null ? $"\n\nCódigo: {code}" : string.Empty) +
                   (facts is { Count: > 0 } ? "\n\n" + string.Join('\n', facts.Select(f => $"{f.Label}: {f.Value}")) : string.Empty) +
                   (buttonUrl is not null ? $"\n\n{buttonLabel}: {buttonUrl}" : string.Empty);
        return Build(toEmail, toName, subject, heading, body, buttonLabel, buttonUrl, text);
    }

    /// <summary>Texto plano de la empresa → párrafos HTML escapados (las líneas en blanco separan párrafos).</summary>
    private static string Paragraphs(string text) =>
        string.Concat(text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => $"<p>{E(p).Replace("\n", "<br>", StringComparison.Ordinal)}</p>"));

    public EmailMessage Welcome(string toEmail, string toName, string companyName, string temporaryPassword, string loginUrl, string? customText = null)
    {
        const string subject = "Tu acceso a Dessti Accesos";
        var greeting = string.IsNullOrWhiteSpace(toName) ? "Hola" : $"Hola {toName}";
        var intro = customText is not null
            ? Paragraphs(customText)
            : $"<p>Se creó tu cuenta en <strong>{E(companyName)}</strong> dentro de Dessti Accesos.</p>";
        var body = $"""
            <p>{E(greeting)},</p>
            {intro}
            <p>Entra con tu correo y esta contraseña temporal. Al iniciar sesión te pediremos crear una propia.</p>
            <table role="presentation" style="margin:16px 0;border-collapse:collapse">
              <tr><td style="padding:6px 0;color:#6B7A93">Correo</td><td style="padding:6px 0 6px 16px;font-weight:600">{E(toEmail)}</td></tr>
              <tr><td style="padding:6px 0;color:#6B7A93">Contraseña temporal</td><td style="padding:6px 0 6px 16px;font-family:monospace;font-weight:600">{E(temporaryPassword)}</td></tr>
            </table>
            """;
        var text = $"{greeting},\n\nSe creó tu cuenta en {companyName}.\nCorreo: {toEmail}\nContraseña temporal: {temporaryPassword}\n\nEntra aquí y crea tu contraseña: {loginUrl}";
        return Build(toEmail, toName, subject, "Bienvenido", body, "Entrar", loginUrl, text);
    }

    public EmailMessage PasswordReset(string toEmail, string toName, string companyName, string resetUrl, int expiresMinutes)
    {
        const string subject = "Restablece tu contraseña — Dessti Accesos";
        var greeting = string.IsNullOrWhiteSpace(toName) ? "Hola" : $"Hola {toName}";
        var body = $"""
            <p>{E(greeting)},</p>
            <p>Recibimos una solicitud para restablecer tu contraseña en <strong>{E(companyName)}</strong>.</p>
            <p>El enlace vence en {expiresMinutes} minutos. Si no lo solicitaste, ignora este correo: tu contraseña no cambia.</p>
            """;
        var text = $"{greeting},\n\nRestablece tu contraseña aquí (vence en {expiresMinutes} minutos): {resetUrl}\n\nSi no lo solicitaste, ignora este correo.";
        return Build(toEmail, toName, subject, "Restablecer contraseña", body, "Crear nueva contraseña", resetUrl, text);
    }

    public EmailMessage TemporaryPasswordIssued(string toEmail, string toName, string companyName, string temporaryPassword, string loginUrl, string? customText = null)
    {
        const string subject = "Tu contraseña fue restablecida — Dessti Accesos";
        var greeting = string.IsNullOrWhiteSpace(toName) ? "Hola" : $"Hola {toName}";
        var intro = customText is not null
            ? Paragraphs(customText)
            : $"<p>Un administrador de <strong>{E(companyName)}</strong> restableció tu contraseña. Por seguridad cerramos tus sesiones abiertas.</p>";
        var body = $"""
            <p>{E(greeting)},</p>
            {intro}
            <p>Entra con esta contraseña temporal; al iniciar sesión te pediremos crear una propia.</p>
            <table role="presentation" style="margin:16px 0;border-collapse:collapse">
              <tr><td style="padding:6px 0;color:#6B7A93">Correo</td><td style="padding:6px 0 6px 16px;font-weight:600">{E(toEmail)}</td></tr>
              <tr><td style="padding:6px 0;color:#6B7A93">Contraseña temporal</td><td style="padding:6px 0 6px 16px;font-family:monospace;font-weight:600">{E(temporaryPassword)}</td></tr>
            </table>
            <p style="font-size:13px;color:#6B7A93">Si no esperabas este cambio, avisa a tu administrador.</p>
            """;
        var text = $"{greeting},\n\nUn administrador de {companyName} restableció tu contraseña.\nCorreo: {toEmail}\nContraseña temporal: {temporaryPassword}\n\nEntra aquí y crea tu contraseña: {loginUrl}";
        return Build(toEmail, toName, subject, "Contraseña restablecida", body, "Entrar", loginUrl, text);
    }

    private static EmailMessage Build(string toEmail, string toName, string subject, string heading, string bodyHtml, string? buttonLabel, string? buttonUrl, string text)
    {
        var button = buttonLabel is null || buttonUrl is null
            ? string.Empty
            : $"""
              <p style="margin:24px 0">
                <a href="{E(buttonUrl)}" style="display:inline-block;background:#1e3a8a;color:#ffffff;font-weight:700;text-decoration:none;padding:12px 28px;border-radius:8px">{E(buttonLabel)}</a>
              </p>
              <p style="font-size:12px;color:#6b7a93;word-break:break-all">Si el botón no funciona, copia este enlace en tu navegador:<br>{E(buttonUrl)}</p>
              """;
        var html = $"""
            <!doctype html>
            <html lang="es"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <meta name="color-scheme" content="light dark"><meta name="supported-color-schemes" content="light dark"></head>
            <body style="margin:0;background:#f7f9fc;font-family:'Segoe UI',system-ui,-apple-system,Arial,sans-serif;color:#1a2640">
              <div style="max-width:560px;margin:0 auto;padding:24px">
                <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="border-collapse:separate"><tr>
                  <td bgcolor="#1e3a8a" style="background:#1e3a8a;border-radius:14px 14px 0 0;padding:24px 28px">
                    <div style="font-size:24px;line-height:28px;font-weight:700"><font color="#ffffff"><span style="color:#ffffff">Dessti</span></font><font color="#93c5fd"><span style="color:#93c5fd">Accesos</span></font></div>
                    <div style="font-size:12px;margin-top:4px"><font color="#c7d7f5"><span style="color:#c7d7f5">por Dess-Ti · Soluciones tecnológicas a la medida</span></font></div>
                  </td>
                </tr></table>
                <div style="background:#fff;border:1px solid #e2e8f0;border-top:none;border-radius:0 0 14px 14px;padding:28px">
                  <h1 style="margin:0 0 16px;font-size:20px;color:#1e3a8a">{E(heading)}</h1>
                  {bodyHtml}
                  {button}
                </div>
                <p style="text-align:center;color:#6b7a93;font-size:12px;margin-top:16px">Dessti Accesos · control de accesos y asistencia</p>
              </div>
            </body></html>
            """;
        return new EmailMessage(toEmail, toName, subject, html, text);
    }

    private static string E(string value) => WebUtility.HtmlEncode(value);
}
