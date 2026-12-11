using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Dessti.Accesos.Api;
using Dessti.Accesos.Api.Endpoints;
using Dessti.Accesos.Api.Security;
using Dessti.Accesos.Application;
using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Infrastructure;
using Dessti.Accesos.Infrastructure.Identity;
using Dessti.Accesos.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, logger) => logger
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

// En desarrollo se genera una clave efímera si no hay una configurada (los tokens dejan de ser válidos al reiniciar).
// En cualquier otro entorno la clave es obligatoria y se valida al arrancar.
if (builder.Environment.IsDevelopment() && (builder.Configuration["Jwt:SigningKey"]?.Length ?? 0) < 32)
{
    builder.Configuration["Jwt:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
}

// Fuera de desarrollo, la URL pública debe ser https y no apuntar a esta máquina: se usa en los enlaces de los correos
// (restablecer contraseña, bienvenida, avisos). Mejor no arrancar que mandar enlaces rotos a los usuarios.
if (!builder.Environment.IsDevelopment())
{
    var publicUrl = builder.Configuration["AppUrl:BaseUrl"];
    if (!Uri.TryCreate(publicUrl, UriKind.Absolute, out var parsed)
        || parsed.Scheme != Uri.UriSchemeHttps
        || parsed.IsLoopback)
    {
        throw new InvalidOperationException(
            "AppUrl:BaseUrl debe ser la dirección pública del sitio con https (por ejemplo https://accesos.empresa.com), no localhost. " +
            "Configúrala en appsettings.Production.json o con la variable de entorno AppUrl__BaseUrl.");
    }
}

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>();

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

// Autenticación JWT. La clave se toma de la misma configuración validada que usa el emisor de tokens.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((options, jwt) =>
    {
        options.MapInboundClaims = false;
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Value.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Value.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Value.SigningKey)),
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "sub",
            RoleClaimType = "role",
        };

        // Los WebSockets del navegador no permiten encabezados: SignalR envía el token en la cadena de consulta.
        // Solo se acepta así en la ruta del hub; el resto de la API exige el encabezado Authorization.
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                if (context.HttpContext.Request.Path.StartsWithSegments(Dessti.Accesos.Api.Realtime.AttendanceHub.Path)
                    && context.Request.Query["access_token"] is { Count: > 0 } token)
                {
                    context.Token = token.ToString();
                }

                return Task.CompletedTask;
            },
        };
    });

// Tiempo real (SignalR): mismo formato JSON que la API, con enums como texto.
builder.Services.AddSignalR(options =>
    {
        options.MaximumReceiveMessageSize = 4 * 1024; // El cliente solo escucha; no hay mensajes grandes de entrada.
        options.KeepAliveInterval = TimeSpan.FromSeconds(15);
    })
    .AddJsonProtocol(options =>
        options.PayloadSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddSingleton<IRealtimeNotifier, Dessti.Accesos.Api.Realtime.SignalRRealtimeNotifier>();

builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
    // Con una contraseña temporal solo se puede cambiarla (y ver /api/me); el resto de la API queda bloqueada.
    .AddPolicy("SuperAdmin", p => p.RequireRole(Roles.SuperAdmin).RequireAssertion(NoPendingPasswordChange))
    .AddPolicy("TenantUser", p => p.RequireClaim(AppClaims.TenantId).RequireAssertion(NoPendingPasswordChange))
    .AddPolicy("Manager", p => p.RequireRole(Roles.Admin, Roles.Supervisor))
    .AddPolicy("AdminOnly", p => p.RequireRole(Roles.Admin))
    .AddPolicy("GroupAdmin", p => p.RequireRole(Roles.GroupAdmin).RequireAssertion(NoPendingPasswordChange));

// Límite de peticiones: general por IP y más estricto para login/refresh (fuerza bruta).
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
        RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 300, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy("auth", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));

    // Pantalla del kiosco: consulta su código cada pocos segundos; tope por IP contra abuso del endpoint anónimo.
    options.AddPolicy("kiosk", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));

    // Búsqueda de direcciones: se consulta mientras se escribe, pero con tope para no abusar del servicio externo.
    options.AddPolicy("geo", http => RateLimitPartition.GetFixedWindowLimiter(
        http.User.FindFirstValue("sub") ?? http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 40, Window = TimeSpan.FromMinutes(1) }));
});

var allowedOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
{
    if (allowedOrigins.Length > 0)
    {
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
    }
}));

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    // IIS/proxy inverso: respeta la IP y el esquema reales del cliente.
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
});

// Los enums viajan como texto ("CheckIn", "Late") en lugar de números: contrato más legible y estable.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// Encabezados de seguridad. La API (JSON, archivos) usa la CSP más estricta; la aplicación web servida desde
// wwwroot usa una CSP propia: solo scripts del mismo origen (sin 'unsafe-inline'), teselas de OpenStreetMap,
// imágenes blob: (logo) y WebSocket del mismo origen para el tiempo real.
const string ApiCsp = "default-src 'none'; frame-ancestors 'none'";
const string WebCsp =
    "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
    "img-src 'self' data: blob: https://tile.openstreetmap.org; font-src 'self'; " +
    "connect-src 'self' ws: wss:; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    var path = context.Request.Path;
    var isApi = path.StartsWithSegments("/api") || path.StartsWithSegments("/hubs") || path.StartsWithSegments("/health");
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    headers["Referrer-Policy"] = "no-referrer";
    headers["Permissions-Policy"] = "geolocation=(self), camera=(), microphone=(), payment=()";
    headers["Content-Security-Policy"] = isApi ? ApiCsp : WebCsp;
    await next();
});

// Aplicación web compilada (web/dist copiada a wwwroot al publicar). Los recursos con hash se cachean un año;
// index.html nunca, para que cada despliegue llegue de inmediato.
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context =>
    {
        var name = context.File.Name;
        context.Context.Response.Headers.CacheControl = name.Equals("index.html", StringComparison.OrdinalIgnoreCase)
            ? "no-cache"
            : context.Context.Request.Path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "public, max-age=3600";
    },
});

app.UseSerilogRequestLogging();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health/live").AllowAnonymous();
app.MapGet("/health/ready", async (AppDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct)
        ? Results.Ok(new { status = "ready" })
        : Results.Problem("La base de datos no responde.", statusCode: StatusCodes.Status503ServiceUnavailable))
    .AllowAnonymous();

app.MapAuth();
app.MapBusiness();

app.MapPlatform();
app.MapGroups();
app.MapHr();
app.MapGeo();
app.MapHub<Dessti.Accesos.Api.Realtime.AttendanceHub>(Dessti.Accesos.Api.Realtime.AttendanceHub.Path);

app.MapGet("/api/me", async (
    ClaimsPrincipal user,
    ICurrentUser current,
    ITenantRepository tenants,
    IEmployeeRepository employees,
    CancellationToken ct) =>
{
    var isTenantUser = current.TenantId != Guid.Empty;
    var tenant = isTenantUser ? await tenants.GetAsync(current.TenantId, ct) : null;
    var employee = current.EmployeeId is { } employeeId ? await employees.GetAsync(employeeId, ct) : null;

    return Results.Ok(new
    {
        userId = current.UserId,
        tenantId = isTenantUser ? current.TenantId : (Guid?)null,
        tenantName = tenant?.Name,
        employeeId = current.EmployeeId,
        fullName = employee?.FullName,
        photoVersion = Dessti.Accesos.Domain.Employees.EmployeePhoto.VersionOf(employee?.PhotoUpdatedAtUtc),
        mustChangePassword = user.HasClaim(AppClaims.PasswordChangeRequired, "1"),
        email = user.FindFirstValue("email"),
        roles = user.FindAll("role").Select(c => c.Value),
        // Administrador de grupo: groupId es su grupo; isGroupMode indica que está en la vista del grupo (no dentro de una empresa).
        groupId = user.FindFirstValue(AppClaims.GroupId),
        isGroupMode = user.FindFirstValue(AppClaims.GroupId) is { } gid && Guid.TryParse(gid, out var g) && g == current.TenantId,
        legalName = tenant?.LegalName,
    });
}).WithTags("Autenticación");

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

// Rutas del frontend (/asistencia, /empleados…): se responde index.html y React Router resuelve la pantalla.
// Las rutas de la API nunca caen aquí: una ruta /api inexistente responde 404 y no una página HTML.
app.MapFallback(async context =>
{
    var index = Path.Combine(app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "index.html");
    if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/hubs") || !File.Exists(index))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    context.Response.ContentType = "text/html; charset=utf-8";
    context.Response.Headers.CacheControl = "no-cache";
    await context.Response.SendFileAsync(index);
}).AllowAnonymous();

// "dotnet run -- simular": datos de prueba para validar el sistema antes de producción (ver scripts\simular-datos.ps1).
// No levanta el servidor web; corre la simulación y termina. Solo funciona en Development y contra una base «sim».
if (args.Contains("simular", StringComparer.OrdinalIgnoreCase))
{
    try
    {
        Environment.ExitCode = await Dessti.Accesos.Api.Simulation.SimulationRunner.RunAsync(app);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"✗ La simulación falló: {ex}");
        Environment.ExitCode = 1;
    }
}
else
{
    await Seeder.RunAsync(app);

    await app.RunAsync();
}

static bool NoPendingPasswordChange(Microsoft.AspNetCore.Authorization.AuthorizationHandlerContext context) =>
    !context.User.HasClaim(AppClaims.PasswordChangeRequired, "1");

/// <summary>Necesario para pruebas de integración con WebApplicationFactory.</summary>
public partial class Program;
