using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Application.Platform;
using Dessti.Accesos.Application.Reporting;
using Dessti.Accesos.Infrastructure.Email;
using Dessti.Accesos.Infrastructure.Geocoding;
using Dessti.Accesos.Infrastructure.Identity;
using Dessti.Accesos.Infrastructure.Jobs;
using Dessti.Accesos.Infrastructure.Persistence;
using Dessti.Accesos.Infrastructure.Platform;
using Dessti.Accesos.Infrastructure.Reporting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dessti.Accesos.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Falta la cadena de conexión 'ConnectionStrings:Default'.");

        services.AddSingleton(TimeProvider.System);

        services.AddDbContext<AppDbContext>(options => options
            .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(3))
            .UseSnakeCaseNamingConvention()
            // Interceptor que fija el tenant de la sesión de PostgreSQL para que la Row-Level Security filtre por empresa.
            .AddInterceptors(new TenantSessionInterceptor()));

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<IEmployeeRepository, EmployeeRepository>();
        services.AddScoped<Application.Notifications.IPushDeviceRepository, PushDeviceRepository>();
        services.AddScoped<Application.Access.IFaceRepository, FaceRepository>();
        services.AddScoped<IWorkSiteRepository, WorkSiteRepository>();
        services.AddScoped<IAccessEventRepository, AccessEventRepository>();
        services.AddScoped<IDeviceRepository, DeviceRepository>();
        services.AddScoped<IAttendanceRepository, AttendanceRepository>();

        services
            .AddIdentityCore<AppUser>(options =>
            {
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.User.RequireUniqueEmail = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            // Segundo factor con app autenticadora (TOTP); la clave se guarda en user_tokens.
            .AddTokenProvider<AuthenticatorTokenProvider<AppUser>>(TokenOptions.DefaultAuthenticatorProvider);

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(o => o.SigningKey.Length >= 32, "Jwt:SigningKey debe tener al menos 32 caracteres.")
            .ValidateOnStart();

        services.AddScoped<AuthService>();
        services.AddScoped<IAuthService>(sp => sp.GetRequiredService<AuthService>());
        services.AddScoped<ITwoFactorService>(sp => sp.GetRequiredService<AuthService>());
        services.AddSingleton<ITemporaryPasswordGenerator, TemporaryPasswordGenerator>();

        services.AddOptions<PlatformOptions>()
            .Bind(configuration.GetSection(PlatformOptions.SectionName))
            .Validate(o => o.Currency.Length == 3, "Platform:Currency debe ser un código ISO 4217 de 3 letras.")
            .ValidateOnStart();
        // Concreto + interfaz en el mismo alcance: el resumen diario usa los métodos internos sin rol de usuario.
        services.AddScoped<PlatformService>();
        services.AddScoped<IPlatformService>(sp => sp.GetRequiredService<PlatformService>());
        services.AddScoped<IAnnouncementFeed, AnnouncementFeed>();
        services.AddScoped<Application.Groups.IGroupService, Platform.GroupService>();
        services.AddScoped<Application.Hr.IHrService, Hr.HrService>();

        services.AddMemoryCache();
        services.AddOptions<GeocodingOptions>().Bind(configuration.GetSection(GeocodingOptions.SectionName));
        services.AddHttpClient<IGeocodingService, PhotonGeocodingService>((sp, client) =>
        {
            var geocoding = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<GeocodingOptions>>().Value;
            client.BaseAddress = new Uri(geocoding.BaseUrl, UriKind.Absolute);
            client.Timeout = TimeSpan.FromSeconds(6);
            // Los servicios públicos de OpenStreetMap piden identificar a la aplicación que consulta.
            client.DefaultRequestHeaders.UserAgent.ParseAdd("DesstiAccesos/1.0");
        });

        // Notificaciones push: FCM (Android) y APNs (iPhone). Cada canal se activa solo si está configurado.
        services.AddOptions<Push.PushOptions>().Bind(configuration.GetSection(Push.PushOptions.SectionName));
        services.AddHttpClient(Push.PushSender.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(10));
        services.AddSingleton<Application.Notifications.IPushSender, Push.PushSender>();
        services.AddScoped<Application.Notifications.IPushNotifier, Application.Notifications.PushNotifier>();

        services.AddOptions<EmailOptions>().Bind(configuration.GetSection(EmailOptions.SectionName));
        services.AddOptions<AppUrlOptions>().Bind(configuration.GetSection(AppUrlOptions.SectionName));
        services.AddSingleton<IEmailSender, MailKitEmailSender>();
        services.AddSingleton<IEmailComposer, EmailComposer>();
        services.AddSingleton<IAppUrlProvider, AppUrlProvider>();
        services.AddScoped<IEmployeeImportReader, ExcelEmployeeImportReader>();
        services.AddScoped<Application.Access.IAccessImportReader, ExcelAccessImportReader>();

        services.AddScoped<IReportGenerator, ReportGenerator>();
        services.AddSingleton<IImageProcessor, Imaging.ImageProcessor>();

        // Firma de integridad: en producción la llave es obligatoria; en desarrollo se deriva de la de los tokens.
        var environment = configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["DOTNET_ENVIRONMENT"] ?? configuration["environment"] ?? "Production";
        services.AddOptions<Security.IntegrityOptions>()
            .Bind(configuration.GetSection(Security.IntegrityOptions.SectionName))
            .PostConfigure(o =>
            {
                if (string.IsNullOrWhiteSpace(o.Key) && string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase))
                {
                    o.DevelopmentFallbackSecret = configuration[$"{JwtOptions.SectionName}:SigningKey"];
                }
            })
            .Validate(o =>
            {
                try
                {
                    _ = o.ResolveKey();
                    return true;
                }
                catch (Exception ex) when (ex is FormatException or InvalidOperationException)
                {
                    return false;
                }
            }, "Integrity:Key es obligatoria (32 bytes o más en Base64).")
            .ValidateOnStart();
        services.AddSingleton<IIntegritySigner, Security.IntegritySigner>();

        services.AddScoped<IIncidenceRepository, IncidenceRepository>();
        services.AddScoped<IShiftRepository, ShiftRepository>();
        services.AddScoped<IKioskRepository, KioskRepository>();
        services.AddScoped<IIntegrityRepository, IntegrityRepository>();
        services.AddScoped<IReminderRepository, ReminderRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<Application.Access.IKioskDisplayService, KioskDisplayService>();

        services.AddOptions<JobsOptions>().Bind(configuration.GetSection(JobsOptions.SectionName));
        services.AddHostedService<AttendanceClosingWorker>();
        services.AddHostedService<ReminderWorker>();
        services.AddHostedService<SelfieRetentionWorker>();
        services.AddHostedService<PlatformDigestWorker>();

        return services;
    }
}
