using Dessti.Accesos.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace Dessti.Accesos.Infrastructure.Email;

public sealed class AppUrlOptions
{
    public const string SectionName = "AppUrl";

    /// <summary>Base pública del frontend, por ejemplo https://accesos.empresa.com. Sin diagonal final.</summary>
    public string BaseUrl { get; set; } = "http://localhost:5173";
}

internal sealed class AppUrlProvider(IOptions<AppUrlOptions> options) : IAppUrlProvider
{
    private string Base => options.Value.BaseUrl.TrimEnd('/');

    public string LoginUrl() => $"{Base}/login";

    public string PasswordResetUrl(string token) => $"{Base}/restablecer?token={Uri.EscapeDataString(token)}";

    public string PageUrl(string path) => $"{Base}/{path.TrimStart('/')}";
}
