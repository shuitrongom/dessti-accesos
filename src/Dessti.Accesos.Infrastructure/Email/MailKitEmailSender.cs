using Dessti.Accesos.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Mail;

namespace Dessti.Accesos.Infrastructure.Email;

public sealed class EmailOptions
{
    public const string SectionName = "Email";
    public bool Enabled { get; set; }
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public bool UseStartTls { get; set; } = true;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromEmail { get; set; } = "no-reply@dessti.local";
    public string FromName { get; set; } = "Dessti Accesos";
}

/// <summary>Envía correo por SMTP con SmtpClient de .NET. Nunca propaga excepciones: registra el fallo y devuelve false.</summary>
internal sealed class MailKitEmailSender(IOptions<EmailOptions> options, ILogger<MailKitEmailSender> logger) : IEmailSender
{
    private readonly EmailOptions _options = options.Value;

    public async Task<bool> SendAsync(EmailMessage message, CancellationToken ct)
    {
        if (!_options.Enabled)
        {
            var isDev = string.Equals(
                Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
                ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? "Production",
                "Development", StringComparison.OrdinalIgnoreCase);
            logger.Log(isDev ? LogLevel.Information : LogLevel.Warning,
                "[Correo simulado] Para: {Email} · Asunto: {Subject}", message.ToEmail, message.Subject);
            if (isDev)
            {
                // Solo en desarrollo: permite probar códigos y enlaces sin enviar correo real.
                logger.LogInformation("[Correo simulado] Contenido:\n{Body}", message.TextBody);
            }

            return true;
        }

        try
        {
            using var smtp = new SmtpClient(_options.Host, _options.Port)
            {
                EnableSsl = _options.UseStartTls,
                Credentials = new NetworkCredential(_options.Username, _options.Password),
                Timeout = 15_000,
            };

            using var mail = new MailMessage
            {
                From = new MailAddress(_options.FromEmail, _options.FromName),
                Subject = message.Subject,
                Body = message.HtmlBody ?? message.TextBody ?? string.Empty,
                IsBodyHtml = message.HtmlBody is not null,
            };
            mail.To.Add(new MailAddress(message.ToEmail, message.ToName));

            await smtp.SendMailAsync(mail, ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "No se pudo enviar el correo a {Email}. Host={Host}:{Port}",
                message.ToEmail, _options.Host, _options.Port);
            return false;
        }
    }
}
