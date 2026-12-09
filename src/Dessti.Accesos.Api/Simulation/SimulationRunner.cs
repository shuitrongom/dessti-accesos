using System.Diagnostics;
using System.Security.Claims;
using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Application.Compliance;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Services;
using Dessti.Accesos.Domain.Tenants;
using Dessti.Accesos.Infrastructure.Identity;
using Dessti.Accesos.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dessti.Accesos.Api.Simulation;

/// <summary>
/// Simulación de uso real para pruebas previas a producción: crea una empresa con N empleados, horarios variados
/// (oficina, matutino, mixto, nocturno, híbrido y campo), simula varios meses de checadas firmadas, cierra cada día
/// con el mismo cálculo de la aplicación, sella la cadena de integridad y la verifica. Después intenta "manipular" la
/// base (modificar, borrar e insertar con fecha pasada) dentro de transacciones que se revierten, para comprobar que
/// cada alteración se detecta.
///
/// Se ejecuta con "dotnet run -- simular" (ver scripts\simular-datos.ps1). Solo en Development y solo contra una base
/// cuyo nombre contenga "sim", para no mezclar datos de prueba con los reales.
/// </summary>
internal static class SimulationRunner
{
    private const string CompanyName = "Simulación Dess-Ti";
    private const string TimeZoneId = "America/Mexico_City";

    private static readonly string[] FirstNames =
    [
        "Alejandro", "María", "José", "Guadalupe", "Juan", "Fernanda", "Luis", "Ana", "Carlos", "Sofía", "Miguel", "Valeria",
        "Jorge", "Daniela", "Ricardo", "Paola", "Diego", "Mariana", "Héctor", "Andrea", "Raúl", "Carolina", "Eduardo", "Karla",
        "Roberto", "Lucía", "Fernando", "Gabriela", "Arturo", "Natalia", "Sergio", "Adriana", "Iván", "Monserrat", "Pablo", "Ximena",
    ];

    private static readonly string[] LastNames =
    [
        "Hernández", "García", "Martínez", "López", "González", "Rodríguez", "Pérez", "Sánchez", "Ramírez", "Flores", "Gómez", "Cruz",
        "Morales", "Reyes", "Jiménez", "Torres", "Díaz", "Vázquez", "Mendoza", "Castillo", "Ortiz", "Ruiz", "Aguilar", "Medina",
        "Herrera", "Rojas", "Guerrero", "Vargas", "Salazar", "Navarro", "Ríos", "Domínguez", "Silva", "Campos", "Cortés", "Luna",
    ];

    private static readonly string[] Departments = ["Operaciones", "Ventas", "Finanzas", "Recursos Humanos", "Tecnología", "Logística", "Atención a clientes"];
    private static readonly string[] JobTitles = ["Analista", "Coordinador", "Auxiliar", "Especialista", "Ejecutivo", "Técnico"];

    private sealed record Options(int Employees, int Months, int Seed, string Password);

    private sealed record Profile(string Name, double LateChance, double AbsentChance, double MissingCheckOutChance);

    private sealed record EmployeePlan(
        Guid Id,
        string Number,
        DateOnly HiredOn,
        DateOnly? TerminatedOn,
        AttendancePolicy Policy,
        WorkWeek Week,
        WorkSite Site,
        HomeLocation? Home,
        Profile Profile);

    public static async Task<int> RunAsync(WebApplication app)
    {
        var options = ReadOptions();
        if (Validate(app, options) is { } problem)
        {
            Console.Error.WriteLine($"✗ {problem}");
            return 2;
        }

        var watch = Stopwatch.StartNew();
        var rng = new Random(options.Seed);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
        var now = app.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var today = LocalDay.Of(now, tz);
        var start = today.AddMonths(-options.Months);
        var end = today.AddDays(-1);

        Console.WriteLine();
        Console.WriteLine($"Simulación: {options.Employees} empleados · {options.Months} meses · {start:yyyy-MM-dd} → {end:yyyy-MM-dd} · semilla {options.Seed}");
        Console.WriteLine(new string('─', 78));

        // 1) Esquema y roles --------------------------------------------------------------------------------
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            foreach (var role in new[] { Roles.SuperAdmin, Roles.Admin, Roles.Supervisor, Roles.Employee })
            {
                if (!await roles.RoleExistsAsync(role))
                {
                    await roles.CreateAsync(new IdentityRole<Guid>(role));
                }
            }
        }

        Console.WriteLine("✓ Base migrada.");

        // 2) Empresa, sedes, políticas, festivos, empleados y usuarios ---------------------------------------
        var (tenantId, plans) = await CreateCompanyAsync(app, options, rng, start, end, now);
        app.Services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("sub", Guid.NewGuid().ToString()), new Claim(AppClaims.TenantId, tenantId.ToString()), new Claim("role", Roles.Admin)],
                "simulacion",
                "sub",
                "role")),
        };
        Console.WriteLine($"✓ Empresa «{CompanyName}» con {plans.Count} empleados ({watch.Elapsed:mm\\:ss}).");

        // 3) Checadas simuladas + cierre de cada día --------------------------------------------------------
        var totals = new Totals();
        var done = 0;
        foreach (var plan in plans)
        {
            await SimulateEmployeeAsync(app, plan, tenantId, tz, start, end, new Random(unchecked((options.Seed * 100_003) + int.Parse(plan.Number[1..], System.Globalization.CultureInfo.InvariantCulture))), totals);
            if (++done % 10 == 0 || done == plans.Count)
            {
                Console.WriteLine($"  … {done}/{plans.Count} empleados · {totals.Events:N0} checadas · {totals.Days:N0} días calculados ({watch.Elapsed:mm\\:ss})");
            }
        }

        Console.WriteLine($"✓ {totals.Events:N0} checadas firmadas, {totals.Attempts:N0} intentos rechazados, {totals.Days:N0} días calculados.");

        // 4) Sellos y verificación --------------------------------------------------------------------------
        int sealedDays;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            sealedDays = await scope.ServiceProvider.GetRequiredService<IntegrityService>().SealPendingDaysAsync(tenantId, CancellationToken.None);
        }

        Console.WriteLine($"✓ {sealedDays} días sellados con cadena SHA-256.");

        var checks = new List<(string Name, bool Passed, string Detail)>();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var first = await db.IntegritySeals.MinAsync(s => s.Date);
            var last = today.AddDays(-IntegrityService.SealDelayDays);
            var report = (await scope.ServiceProvider.GetRequiredService<IntegrityService>().VerifyAsync(first, last, CancellationToken.None)).Value;
            checks.Add((
                "Integridad de los datos simulados",
                report.Status == IntegrityStatus.Verified && report.ChainIntact,
                $"{report.Status}: {report.EventsChecked:N0} registros, {report.SealedDays} sellos, cadena {(report.ChainIntact ? "íntegra" : "ROTA")}, firmas fallidas {report.SignatureFailures}"));

            await RunTamperChecksAsync(app, db, tenantId, first, last, checks, now);

            // Tras revertir las pruebas de manipulación todo debe seguir íntegro.
            await using var again = app.Services.CreateAsyncScope();
            var recheck = (await again.ServiceProvider.GetRequiredService<IntegrityService>().VerifyAsync(first, last, CancellationToken.None)).Value;
            checks.Add(("Integridad intacta tras revertir las pruebas", recheck.Status == IntegrityStatus.Verified, recheck.Status.ToString()));

            await PrintSummaryAsync(db);
        }

        Console.WriteLine();
        Console.WriteLine("Resultado de las verificaciones");
        Console.WriteLine(new string('─', 78));
        foreach (var (name, passed, detail) in checks)
        {
            Console.WriteLine($"  {(passed ? "✓" : "✗")} {name}");
            Console.WriteLine($"      {detail}");
        }

        var ok = checks.All(c => c.Passed);
        Console.WriteLine();
        Console.WriteLine(ok ? $"✓ TODO CORRECTO ({watch.Elapsed:mm\\:ss})" : "✗ HAY VERIFICACIONES FALLIDAS");
        return ok ? 0 : 1;
    }

    // ------------------------------------------------------------------------------------------------------

    private static Options ReadOptions()
    {
        static int Number(string name, int fallback) =>
            int.TryParse(Environment.GetEnvironmentVariable(name), out var value) && value > 0 ? value : fallback;

        return new Options(
            Math.Clamp(Number("SIM_EMPLEADOS", 150), 5, 2000),
            Math.Clamp(Number("SIM_MESES", 4), 1, 12),
            Number("SIM_SEMILLA", 2026),
            Environment.GetEnvironmentVariable("SIM_PASSWORD") ?? string.Empty);
    }

    private static string? Validate(WebApplication app, Options options)
    {
        if (!app.Environment.IsDevelopment())
        {
            return "La simulación solo corre en Development. No la ejecutes en el servidor de producción.";
        }

        var connection = new NpgsqlConnectionStringBuilder(app.Configuration.GetConnectionString("Default"));
        if (connection.Database?.Contains("sim", StringComparison.OrdinalIgnoreCase) != true
            && Environment.GetEnvironmentVariable("SIM_FORZAR") != "1")
        {
            return $"La base «{connection.Database}» no parece de simulación (su nombre debe contener «sim»). Usa scripts\\simular-datos.ps1, que crea una aparte.";
        }

        if (options.Password.Length < 12)
        {
            return "Falta SIM_PASSWORD (mínimo 12 caracteres con mayúscula, minúscula, número y símbolo). Usa scripts\\simular-datos.ps1.";
        }

        return null;
    }

    private static T Ok<T>(Result<T> result) =>
        result.IsSuccess ? result.Value : throw new InvalidOperationException(result.Error!.Message);

    private static void Ok(Result result)
    {
        if (result.IsFailure)
        {
            throw new InvalidOperationException(result.Error!.Message);
        }
    }

    private static async Task<(Guid TenantId, List<EmployeePlan> Plans)> CreateCompanyAsync(
        WebApplication app, Options options, Random rng, DateOnly start, DateOnly end, DateTimeOffset now)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AppDbContext>();

        if (await db.WithSystemScopeAsync(() => db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Name == CompanyName), CancellationToken.None))
        {
            throw new InvalidOperationException($"Ya existe la empresa «{CompanyName}» en esta base. Elimina la base de simulación y vuelve a ejecutar.");
        }

        var tenant = Ok(Tenant.Create(CompanyName, TimeZoneId, now, BillingCycle.Monthly, 0m));
        Ok(tenant.SetEmployeeLimit(null));
        db.UseTenant(tenant.Id);
        db.Tenants.Add(tenant);
        db.BillingChanges.Add(tenant.RecordInitialBilling(null, now));
        await db.SaveChangesAsync();

        // Sedes ------------------------------------------------------------------------------------------------
        var hq = Ok(WorkSite.Create(tenant.Id, "Matriz CDMX", 19.432608, -99.133209, 150, "Centro Histórico, Ciudad de México", requireInside: true));
        var branch = Ok(WorkSite.Create(tenant.Id, "Sucursal Monterrey", 25.686614, -100.316113, 120, "Centro, Monterrey, Nuevo León", requireInside: false));
        db.WorkSites.AddRange(hq, branch);

        // Horarios ---------------------------------------------------------------------------------------------
        static PolicyDay Work(DayOfWeek d, string from, string to, int meal) =>
            new(d, true, TimeOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture), TimeOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture), 10, 30, meal);
        static PolicyDay Rest(DayOfWeek d) => new(d, false, TimeOnly.MinValue, TimeOnly.MinValue, 0, 0);
        static IEnumerable<PolicyDay> Week(Func<DayOfWeek, PolicyDay> monToFri, Func<DayOfWeek, PolicyDay> saturday) =>
            Enum.GetValues<DayOfWeek>().Select(d => d switch
            {
                DayOfWeek.Saturday => saturday(d),
                DayOfWeek.Sunday => Rest(d),
                _ => monToFri(d),
            });

        var office = Ok(AttendancePolicy.Create(tenant.Id, "Oficina 9:00 a 18:00", Week(d => Work(d, "09:00", "18:00", 60), Rest)));
        var morning = Ok(AttendancePolicy.Create(tenant.Id, "Matutino 7:00 a 15:00", Week(d => Work(d, "07:00", "15:00", 30), Rest)));
        var mixed = Ok(AttendancePolicy.Create(tenant.Id, "Mixto L-V 8:00 a 17:00 · Sáb 8:00 a 13:00", Week(d => Work(d, "08:00", "17:00", 60), d => Work(d, "08:00", "13:00", 0))));
        var night = Ok(AttendancePolicy.Create(tenant.Id, "Nocturno 22:00 a 06:00", Week(d => Work(d, "22:00", "06:00", 45), Rest)));
        db.Policies.AddRange(office, morning, mixed, night);

        // Festivos ---------------------------------------------------------------------------------------------
        foreach (var (date, name) in Holidays(start.Year, end.Year).Where(h => h.Date >= start && h.Date <= end))
        {
            db.Holidays.Add(Ok(Holiday.Create(tenant.Id, date, name)));
        }

        // Empleados --------------------------------------------------------------------------------------------
        var profiles = new[]
        {
            new Profile("Puntual", 0.03, 0.008, 0.01),
            new Profile("Regular", 0.10, 0.03, 0.03),
            new Profile("Problemático", 0.25, 0.08, 0.08),
        };

        var employees = new List<Employee>();
        var plans = new List<EmployeePlan>();
        var supervisorCount = Math.Max(1, Math.Min(8, options.Employees / 15));
        var supervisors = new List<Employee>();
        var span = end.DayNumber - start.DayNumber;

        for (var i = 0; i < options.Employees; i++)
        {
            var number = $"E{i + 1:0000}";
            var name = $"{FirstNames[rng.Next(FirstNames.Length)]} {LastNames[rng.Next(LastNames.Length)]} {LastNames[rng.Next(LastNames.Length)]}";
            var department = Departments[i % Departments.Length];

            // Algunos entran durante el periodo y algunos se dan de baja, para probar altas y bajas a mitad de mes.
            var hired = i % 30 == 7 ? start.AddDays(rng.Next(10, span - 20)) : start.AddDays(-rng.Next(200, 1100));
            DateOnly? terminated = i % 50 == 11 ? start.AddDays(rng.Next(span / 2, span - 5)) : null;

            var employee = Ok(Employee.Create(tenant.Id, number, name, $"empleado{i + 1:0000}@simulacion.test", hired, now, department, JobTitles[rng.Next(JobTitles.Length)]));

            var policy = rng.NextDouble() switch
            {
                < 0.55 => office,
                < 0.75 => morning,
                < 0.90 => mixed,
                _ => night,
            };
            var site = rng.NextDouble() < 0.7 ? hq : branch;
            employee.AssignPolicy(policy.Id);
            employee.AssignWorkSite(site.Id);

            // Modalidad: 75% oficina, 20% híbrido (miércoles y viernes en casa), 5% campo.
            var week = WorkWeek.AllOffice;
            HomeLocation? home = null;
            var roll = rng.NextDouble();
            if (roll >= 0.95)
            {
                week = Ok(WorkWeek.FromCode("AAAAAAA"));
            }
            else if (roll >= 0.75)
            {
                var (lat, lon) = Around(rng, site.Latitude, site.Longitude, 9000, 1500);
                home = Ok(HomeLocation.Create($"Domicilio de {name}", lat, lon, 100));
                week = Ok(WorkWeek.FromCode("OOOHOHO"));
                Ok(employee.ConfigureWorkModality(week, home));
            }

            if (i < supervisorCount)
            {
                supervisors.Add(employee);
            }
            else
            {
                employee.AssignManager(supervisors[i % supervisors.Count].Id);
            }

            if (terminated is { } termination)
            {
                Ok(employee.Terminate(termination));
            }

            employees.Add(employee);
            plans.Add(new EmployeePlan(employee.Id, number, hired, terminated, policy, week, site, home, profiles[PickProfile(rng)]));
        }

        db.Employees.AddRange(employees);
        await db.SaveChangesAsync();

        // Usuarios para probar los tres paneles: administrador, un supervisor y un empleado ----------------------
        var auth = services.GetRequiredService<IAuthService>();
        async Task CreateUserAsync(string email, string role, Guid? employeeId)
        {
            var created = await auth.CreateUserAsync(new NewUser(tenant.Id, email, options.Password, role, employeeId), CancellationToken.None);
            if (created.Error is { } error)
            {
                throw new InvalidOperationException($"No se pudo crear {email}: {error.Message}");
            }
        }

        await CreateUserAsync("admin@simulacion.test", Roles.Admin, null);
        await CreateUserAsync(supervisors[0].Email, Roles.Supervisor, supervisors[0].Id);
        var regular = employees.First(e => !supervisors.Contains(e) && e.IsActive);
        await CreateUserAsync(regular.Email, Roles.Employee, regular.Id);

        Console.WriteLine($"  Usuarios: admin@simulacion.test (Admin) · {supervisors[0].Email} (Supervisor) · {regular.Email} (Empleado)");
        return (tenant.Id, plans);

        static int PickProfile(Random random) => random.NextDouble() switch { < 0.6 => 0, < 0.9 => 1, _ => 2 };
    }

    private static IEnumerable<(DateOnly Date, string Name)> Holidays(int fromYear, int toYear)
    {
        static DateOnly NthMonday(int year, int month, int nth)
        {
            var date = new DateOnly(year, month, 1);
            while (date.DayOfWeek != DayOfWeek.Monday)
            {
                date = date.AddDays(1);
            }

            return date.AddDays(7 * (nth - 1));
        }

        for (var year = fromYear; year <= toYear; year++)
        {
            yield return (new DateOnly(year, 1, 1), "Año Nuevo");
            yield return (NthMonday(year, 2, 1), "Día de la Constitución");
            yield return (NthMonday(year, 3, 3), "Natalicio de Benito Juárez");
            yield return (new DateOnly(year, 5, 1), "Día del Trabajo");
            yield return (new DateOnly(year, 9, 16), "Día de la Independencia");
            yield return (NthMonday(year, 11, 3), "Día de la Revolución");
            yield return (new DateOnly(year, 12, 25), "Navidad");
        }
    }

    private static (double Lat, double Lon) Around(Random rng, double lat, double lon, double maxMeters, double minMeters = 0)
    {
        var distance = minMeters + ((maxMeters - minMeters) * Math.Sqrt(rng.NextDouble()));
        var angle = rng.NextDouble() * 2 * Math.PI;
        return (
            Math.Round(lat + (distance * Math.Cos(angle) / 111_320.0), 6),
            Math.Round(lon + (distance * Math.Sin(angle) / (111_320.0 * Math.Cos(lat * Math.PI / 180))), 6));
    }

    private sealed class Totals
    {
        public int Events;
        public int Attempts;
        public int Days;
    }

    private static async Task SimulateEmployeeAsync(
        WebApplication app, EmployeePlan plan, Guid tenantId, TimeZoneInfo tz, DateOnly start, DateOnly end, Random rng, Totals totals)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AppDbContext>();
        db.UseTenant(tenantId);

        var holidays = (await db.Holidays.AsNoTracking().Select(h => h.Date).ToListAsync()).ToHashSet();
        var from = start > plan.HiredOn ? start : plan.HiredOn;
        var to = plan.TerminatedOn is { } t && t < end ? t : end;

        var officeZone = new ZoneSnapshot(WorkZoneKind.Office, plan.Site.Name, plan.Site.Latitude, plan.Site.Longitude, plan.Site.RadiusMeters);
        var homeZone = plan.Home is { } h ? new ZoneSnapshot(WorkZoneKind.Home, "Domicilio", h.Latitude, h.Longitude, h.RadiusMeters) : null;
        var events = new List<AccessEvent>();

        for (var date = from; date <= to; date = date.AddDays(1))
        {
            if (holidays.Contains(date) || plan.Policy.DayFor(date.DayOfWeek) is not { IsWorkday: true } day)
            {
                continue;
            }

            if (rng.NextDouble() < plan.Profile.AbsentChance)
            {
                continue; // Falta: no hay registros.
            }

            var mode = plan.Week.For(date.DayOfWeek);
            var zone = mode switch { WorkMode.Home when homeZone is not null => homeZone, WorkMode.Anywhere => null, _ => officeZone };
            var tolerance = day.LateToleranceMinutes;

            var late = rng.NextDouble() < plan.Profile.LateChance;
            var checkInOffset = late ? rng.Next(tolerance + 1, Math.Max(tolerance + 2, day.AbsenceThresholdMinutes)) : rng.Next(-20, tolerance + 1);
            var checkIn = day.ScheduledStart(date).AddMinutes(checkInOffset);

            AddEvent(AccessKind.CheckIn, checkIn);

            // Intento rechazado antes de lograr registrar (fuera de la geocerca).
            if (zone is not null && rng.NextDouble() < 0.006)
            {
                var (lat, lon) = Around(rng, zone.Latitude, zone.Longitude, zone.RadiusMeters + 900, zone.RadiusMeters + 250);
                var attempt = AccessAttempt.Create(
                    tenantId, plan.Id, AccessKind.CheckIn, AccessRejection.OutsideGeofence,
                    LocalDay.ToUtc(checkIn.AddMinutes(-rng.Next(2, 9)), tz), lat, lon,
                    (int)GeoMath.DistanceMeters(zone.Latitude, zone.Longitude, lat, lon), $"187.{rng.Next(130, 190)}.{rng.Next(1, 254)}.{rng.Next(1, 254)}");
                attempt.SetAccuracy(rng.Next(8, 45));
                attempt.RecordContext(null, zone);
                db.AccessAttempts.Add(attempt);
                totals.Attempts++;
            }

            var lastPunch = checkIn;
            if (day.MealMinutes > 0 && rng.NextDouble() > 0.02)
            {
                var mealStart = day.ScheduledStart(date).AddMinutes((day.ShiftMinutes / 2) + rng.Next(-20, 21));
                if (mealStart > lastPunch)
                {
                    AddEvent(AccessKind.MealStart, mealStart);
                    lastPunch = mealStart;
                    if (rng.NextDouble() > 0.03)
                    {
                        var mealEnd = mealStart.AddMinutes(day.MealMinutes + rng.Next(-5, 13));
                        AddEvent(AccessKind.MealEnd, mealEnd);
                        lastPunch = mealEnd;
                    }
                }
            }

            if (rng.NextDouble() >= plan.Profile.MissingCheckOutChance)
            {
                var earlyLeave = rng.NextDouble() < 0.04;
                var checkOut = day.ScheduledEnd(date).AddMinutes(earlyLeave ? -rng.Next(15, 91) : rng.Next(-5, 46));
                if (checkOut <= lastPunch)
                {
                    checkOut = lastPunch.AddMinutes(30);
                }

                AddEvent(AccessKind.CheckOut, checkOut);
            }

            void AddEvent(AccessKind kind, DateTime local)
            {
                var occurred = LocalDay.ToUtc(local, tz);
                var recorded = occurred.AddSeconds(rng.Next(1, 5));
                var viaWeb = rng.NextDouble() < 0.2;
                var adminCapture = rng.NextDouble() < 0.01;
                double? lat = null, lon = null;
                bool? inside = null;
                double? accuracy = null;
                if (zone is not null)
                {
                    (lat, lon) = Around(rng, zone.Latitude, zone.Longitude, zone.RadiusMeters * 0.8);
                    inside = true;
                    accuracy = rng.Next(5, 40);
                }
                else if (mode == WorkMode.Anywhere)
                {
                    (lat, lon) = Around(rng, plan.Site.Latitude, plan.Site.Longitude, 4000);
                    accuracy = rng.Next(8, 60);
                }

                var ip = zone?.Kind == WorkZoneKind.Office ? $"10.20.{rng.Next(1, 40)}.{rng.Next(2, 250)}" : $"187.{rng.Next(130, 190)}.{rng.Next(1, 254)}.{rng.Next(1, 254)}";
                var source = adminCapture || viaWeb ? AccessSource.Web : AccessSource.Mobile;
                var created = AccessEvent.Create(tenantId, plan.Id, kind, occurred, recorded, source, lat, lon, inside, null, ip, !adminCapture, accuracy);
                created.RecordZone(zone);
                events.Add(created);
            }
        }

        db.AccessEvents.AddRange(events);
        await db.SaveChangesAsync(); // Aquí se firma cada registro (HMAC-SHA256).
        totals.Events += events.Count;

        // Cierre de cada día con el mismo cálculo que usa la aplicación (faltas, retardos, horas extra, etc.).
        var attendance = services.GetRequiredService<AttendanceService>();
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            var result = await attendance.RecalculateAsync(tenantId, plan.Id, date, CancellationToken.None);
            if (result.IsFailure)
            {
                throw new InvalidOperationException($"No se pudo calcular {plan.Number} {date}: {result.Error!.Message}");
            }

            totals.Days++;
        }

        await db.SaveChangesAsync();
    }

    private static async Task PrintSummaryAsync(AppDbContext db)
    {
        Console.WriteLine();
        Console.WriteLine("Resumen de datos generados");
        Console.WriteLine(new string('─', 78));
        Console.WriteLine($"  Empleados activos / dados de baja : {await db.Employees.CountAsync(e => e.IsActive):N0} / {await db.Employees.CountAsync(e => !e.IsActive):N0}");
        Console.WriteLine($"  Registros de acceso firmados      : {await db.AccessEvents.CountAsync():N0}");
        Console.WriteLine($"  Intentos rechazados               : {await db.AccessAttempts.CountAsync():N0}");
        Console.WriteLine($"  Sellos diarios encadenados        : {await db.IntegritySeals.CountAsync():N0}");
        var byStatus = await db.AttendanceDays.GroupBy(d => d.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        foreach (var item in byStatus.OrderByDescending(x => x.Count))
        {
            Console.WriteLine($"  Días con estado {item.Key,-18}: {item.Count:N0}");
        }
    }

    // ------------------------------------------------------------------------------------------------------
    // Pruebas de manipulación. Cada una ocurre dentro de una transacción que SIEMPRE se revierte.
    // ------------------------------------------------------------------------------------------------------

    private static async Task RunTamperChecksAsync(
        WebApplication app, AppDbContext _, Guid tenantId, DateOnly from, DateOnly to, List<(string, bool, string)> checks, DateTimeOffset now)
    {
        async Task<IntegrityReportDto> InsideRolledBackTransactionAsync(Func<AppDbContext, Task> tamper)
        {
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var integrity = scope.ServiceProvider.GetRequiredService<IntegrityService>();
            var strategy = db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync();
                try
                {
                    await tamper(db);
                    return (await integrity.VerifyAsync(from, to, CancellationToken.None)).Value;
                }
                finally
                {
                    await tx.RollbackAsync();
                }
            });
        }

        const string Unlock = "ALTER TABLE access_events DISABLE TRIGGER access_events_immutable";

        // A) Alterar el contenido de un registro directamente en la base (con el candado de inmutabilidad abierto).
        var altered = await InsideRolledBackTransactionAsync(async db =>
        {
            await db.Database.ExecuteSqlRawAsync(Unlock);
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE access_events SET latitude = latitude + 0.0005 WHERE id = (SELECT id FROM access_events WHERE latitude IS NOT NULL ORDER BY occurred_at_utc LIMIT 1)");
        });
        checks.Add((
            "Detecta un registro modificado en la base",
            altered.Status == IntegrityStatus.Tampered && altered.SignatureFailures >= 1,
            $"{altered.Status}: firmas fallidas {altered.SignatureFailures}"));

        // B) Borrar un registro.
        var deleted = await InsideRolledBackTransactionAsync(async db =>
        {
            await db.Database.ExecuteSqlRawAsync(Unlock);
            await db.Database.ExecuteSqlRawAsync(
                "DELETE FROM access_events WHERE id = (SELECT id FROM access_events ORDER BY occurred_at_utc LIMIT 1)");
        });
        checks.Add((
            "Detecta un registro borrado de la base",
            deleted.Status == IntegrityStatus.Tampered && deleted.BrokenSeals >= 1,
            $"{deleted.Status}: sellos que no coinciden {deleted.BrokenSeals}"));

        // C) Insertar un registro con fecha de un día ya sellado y una firma legítima (como si lo hiciera quien tiene la llave).
        //    Se guarda "ahora", es decir, después del sello: queda como registro tardío no justificado.
        async Task ForgeAsync(AppDbContext db, DateTimeOffset recordedAt)
        {
            db.UseTenant(tenantId);
            var employeeId = await db.Employees.Where(e => e.IsActive).Select(e => e.Id).FirstAsync();
            var tz = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
            var sealedDay = from.AddDays(20);
            var forged = AccessEvent.Create(
                tenantId, employeeId, AccessKind.CheckOut, LocalDay.ToUtc(sealedDay.ToDateTime(new TimeOnly(23, 0)), tz), recordedAt, AccessSource.Web);
            db.AccessEvents.Add(forged);
            await db.SaveChangesAsync();
        }

        var inserted = await InsideRolledBackTransactionAsync(db => ForgeAsync(db, DateTimeOffset.UtcNow));
        checks.Add((
            "Detecta un registro insertado con fecha pasada",
            inserted.Status == IntegrityStatus.Tampered && inserted.Issues.Any(i => i.Code == "seal.late_insert"),
            $"{inserted.Status}: {inserted.Issues.Count(i => i.Code == "seal.late_insert")} registro(s) fuera de sello"));

        // D) Igual, pero falsificando también la fecha de captura para que parezca anterior al sello: el sello ya no cuadra.
        var backdated = await InsideRolledBackTransactionAsync(db => ForgeAsync(db, now));
        checks.Add((
            "Detecta un registro insertado con fecha de captura falsificada",
            backdated.Status == IntegrityStatus.Tampered && backdated.BrokenSeals >= 1,
            $"{backdated.Status}: sellos que no coinciden {backdated.BrokenSeals}"));
    }
}
