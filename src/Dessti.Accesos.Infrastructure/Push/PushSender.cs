using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dessti.Accesos.Application.Notifications;
using Dessti.Accesos.Domain.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dessti.Accesos.Infrastructure.Push;

public sealed class PushOptions
{
    public const string SectionName = "Push";

    public FcmOptions Fcm { get; set; } = new();
    public ApnsOptions Apns { get; set; } = new();

    public sealed class FcmOptions
    {
        /// <summary>Ruta del JSON de la cuenta de servicio de Firebase (fuera del sitio y con permisos restringidos).</summary>
        public string ServiceAccountPath { get; set; } = string.Empty;
    }

    public sealed class ApnsOptions
    {
        /// <summary>Ruta de la clave .p8 de APNs.</summary>
        public string KeyPath { get; set; } = string.Empty;

        public string KeyId { get; set; } = string.Empty;
        public string TeamId { get; set; } = string.Empty;
        public string BundleId { get; set; } = "com.dessti.accesos";

        /// <summary>true solo para builds de desarrollo; TestFlight y App Store usan producción.</summary>
        public bool Sandbox { get; set; }
    }
}

/// <summary>
/// Envío de notificaciones push sin librerías externas: Android por FCM HTTP v1 (OAuth con JWT RS256 de la cuenta de
/// servicio) e iPhone directo a APNs por HTTP/2 (JWT ES256 con la clave .p8). Cada canal se activa solo si está configurado.
/// </summary>
internal sealed class PushSender(IHttpClientFactory httpFactory, IOptions<PushOptions> options, TimeProvider clock, ILogger<PushSender> logger) : IPushSender, IDisposable
{
    public const string HttpClientName = "push";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly PushOptions _options = options.Value;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private FcmCredentials? _fcm;
    private string? _fcmToken;
    private DateTimeOffset _fcmTokenExpires;

    private ECDsa? _apnsKey;
    private string? _apnsJwt;
    private DateTimeOffset _apnsJwtIssued;

    public async Task<PushOutcome> SendAsync(PushMessage message, PushPlatform platform, string token, CancellationToken ct)
    {
        try
        {
            return platform == PushPlatform.Android
                ? await SendFcmAsync(message, token, ct)
                : await SendApnsAsync(message, token, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Error al enviar push ({Platform}).", platform);
            return PushOutcome.Failed;
        }
    }

    /* ───────────── Android: FCM HTTP v1 ───────────── */

    private sealed record FcmCredentials(string ProjectId, string ClientEmail, RSA Key);

    private FcmCredentials? LoadFcm()
    {
        if (_fcm is not null)
        {
            return _fcm;
        }

        var path = _options.Fcm.ServiceAccountPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;
        var rsa = RSA.Create();
        rsa.ImportFromPem(root.GetProperty("private_key").GetString());
        _fcm = new FcmCredentials(root.GetProperty("project_id").GetString()!, root.GetProperty("client_email").GetString()!, rsa);
        return _fcm;
    }

    private async Task<string> FcmAccessTokenAsync(FcmCredentials credentials, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (_fcmToken is not null && now < _fcmTokenExpires - TimeSpan.FromMinutes(5))
        {
            return _fcmToken;
        }

        await _gate.WaitAsync(ct);
        try
        {
            now = clock.GetUtcNow();
            if (_fcmToken is not null && now < _fcmTokenExpires - TimeSpan.FromMinutes(5))
            {
                return _fcmToken;
            }

            var header = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT" }));
            var claims = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new
            {
                iss = credentials.ClientEmail,
                scope = "https://www.googleapis.com/auth/firebase.messaging",
                aud = "https://oauth2.googleapis.com/token",
                iat = now.ToUnixTimeSeconds(),
                exp = now.AddMinutes(55).ToUnixTimeSeconds(),
            }));
            var signature = credentials.Key.SignData(Encoding.ASCII.GetBytes($"{header}.{claims}"), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var assertion = $"{header}.{claims}.{Base64Url(signature)}";

            var client = httpFactory.CreateClient(HttpClientName);
            using var response = await client.PostAsync(
                "https://oauth2.googleapis.com/token",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                    ["assertion"] = assertion,
                }),
                ct);
            response.EnsureSuccessStatusCode();
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            _fcmToken = body.RootElement.GetProperty("access_token").GetString()!;
            _fcmTokenExpires = now.AddSeconds(body.RootElement.GetProperty("expires_in").GetInt32());
            return _fcmToken;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<PushOutcome> SendFcmAsync(PushMessage message, string token, CancellationToken ct)
    {
        var credentials = LoadFcm();
        if (credentials is null)
        {
            return PushOutcome.NotConfigured;
        }

        var accessToken = await FcmAccessTokenAsync(credentials, ct);
        var payload = new
        {
            message = new
            {
                token,
                notification = new { title = message.Title, body = message.Body },
                data = message.Route is null ? null : new Dictionary<string, string> { ["route"] = message.Route },
                android = new { priority = "HIGH", notification = new { channel_id = "default" } },
            },
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://fcm.googleapis.com/v1/projects/{credentials.ProjectId}/messages:send")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload, Json), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await httpFactory.CreateClient(HttpClientName).SendAsync(request, ct);
        if (response.IsSuccessStatusCode)
        {
            return PushOutcome.Sent;
        }

        var text = await response.Content.ReadAsStringAsync(ct);
        if (response.StatusCode == HttpStatusCode.NotFound || text.Contains("UNREGISTERED", StringComparison.Ordinal)
            || (response.StatusCode == HttpStatusCode.BadRequest && text.Contains("registration token", StringComparison.OrdinalIgnoreCase)))
        {
            return PushOutcome.InvalidToken;
        }

        logger.LogWarning("FCM respondió {Status}: {Body}", (int)response.StatusCode, text.Length > 300 ? text[..300] : text);
        return PushOutcome.Failed;
    }

    /* ───────────── iPhone: APNs por HTTP/2 ───────────── */

    private string? ApnsJwt()
    {
        var apns = _options.Apns;
        if (string.IsNullOrWhiteSpace(apns.KeyPath) || string.IsNullOrWhiteSpace(apns.KeyId) || string.IsNullOrWhiteSpace(apns.TeamId) || !File.Exists(apns.KeyPath))
        {
            return null;
        }

        var now = clock.GetUtcNow();
        // Apple pide renovar el token entre 20 y 60 minutos.
        if (_apnsJwt is not null && now - _apnsJwtIssued < TimeSpan.FromMinutes(40))
        {
            return _apnsJwt;
        }

        _apnsKey ??= CreateApnsKey(apns.KeyPath);
        var header = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "ES256", kid = apns.KeyId }));
        var claims = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { iss = apns.TeamId, iat = now.ToUnixTimeSeconds() }));
        var signature = _apnsKey.SignData(Encoding.ASCII.GetBytes($"{header}.{claims}"), HashAlgorithmName.SHA256);
        _apnsJwt = $"{header}.{claims}.{Base64Url(signature)}";
        _apnsJwtIssued = now;
        return _apnsJwt;
    }

    private static ECDsa CreateApnsKey(string path)
    {
        var key = ECDsa.Create();
        key.ImportFromPem(File.ReadAllText(path));
        return key;
    }

    private async Task<PushOutcome> SendApnsAsync(PushMessage message, string token, CancellationToken ct)
    {
        var jwt = ApnsJwt();
        if (jwt is null)
        {
            return PushOutcome.NotConfigured;
        }

        var apns = _options.Apns;
        var host = apns.Sandbox ? "api.sandbox.push.apple.com" : "api.push.apple.com";
        var payload = new Dictionary<string, object?>
        {
            ["aps"] = new { alert = new { title = message.Title, body = message.Body }, sound = "default" },
        };
        if (message.Route is not null)
        {
            payload["route"] = message.Route;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://{host}/3/device/{token}")
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = new StringContent(JsonSerializer.Serialize(payload, Json), Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("authorization", $"bearer {jwt}");
        request.Headers.TryAddWithoutValidation("apns-topic", apns.BundleId);
        request.Headers.TryAddWithoutValidation("apns-push-type", "alert");
        request.Headers.TryAddWithoutValidation("apns-priority", "10");

        using var response = await httpFactory.CreateClient(HttpClientName).SendAsync(request, ct);
        if (response.IsSuccessStatusCode)
        {
            return PushOutcome.Sent;
        }

        var text = await response.Content.ReadAsStringAsync(ct);
        if (response.StatusCode == HttpStatusCode.Gone || text.Contains("BadDeviceToken", StringComparison.Ordinal) || text.Contains("Unregistered", StringComparison.Ordinal))
        {
            return PushOutcome.InvalidToken;
        }

        logger.LogWarning("APNs respondió {Status}: {Body}", (int)response.StatusCode, text.Length > 300 ? text[..300] : text);
        return PushOutcome.Failed;
    }

    public void Dispose()
    {
        _gate.Dispose();
        _fcm?.Key.Dispose();
        _apnsKey?.Dispose();
    }

    private static string Base64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
