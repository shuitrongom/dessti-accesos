using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Platform;
using Dessti.Accesos.Domain.Audit;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Platform;
using Dessti.Accesos.Domain.Tenants;
using Dessti.Accesos.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Dessti.Accesos.Infrastructure.Platform;

public sealed class PlatformOptions
{
    public const string SectionName = "Platform";

    /// <summary>Moneda en la que se expresan los cobros (ISO 4217).</summary>
    public string Currency { get; set; } = "MXN";
}

/// <summary>
/// Operaciones del super administrador. Trabaja por encima del aislamiento por empresa
/// (IgnoreQueryFilters) y por eso verifica el rol en cada operación, además de la política del endpoint.
/// </summary>
internal sealed class PlatformService(
    AppDbContext db,
    IAuthService auth,
    ICurrentUser currentUser,
    IOptions<PlatformOptions> options,
    IHostEnvironment hostEnvironment,
    TimeProvider clock) : IPlatformService
{
    private const int ActivityDays = 14;
    private const int MaxAnnouncements = 100;
    private const int ChargeSoonDays = 3;
    private const int IdleDays = 7;
    private const int SealLateDays = 2;
    private const double PlanNearRatio = 0.9;
    private const int MaxAuditEntries = 200;
    private const int UpcomingWindowDays = 30;
    private const int UpcomingListSize = 8;
    private const int SignupMonths = 12;

    private static readonly Error Forbidden = Error.Forbidden("platform.forbidden", "Solo el super administrador puede realizar esta acción.");
    private static readonly Error TenantNotFound = Error.NotFound("tenant.not_found", "La empresa no existe.");

    /// <summary>
    /// Verifica el rol y, solo entonces, abre el alcance de plataforma (la RLS deja ver todas las empresas).
    /// </summary>
    private async Task<bool> AuthorizeAsync(CancellationToken ct)
    {
        if (!currentUser.IsInRole(Roles.SuperAdmin))
        {
            return false;
        }

        await db.EnterPlatformScopeAsync(ct);
        return true;
    }

    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    public async Task<Result<PlatformOverviewDto>> OverviewAsync(CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        var tenants = await db.Tenants.IgnoreQueryFilters().AsNoTracking().ToListAsync(ct);
        var employees = await ActiveEmployeesByTenantAsync(ct);
        var active = tenants.Where(t => t.IsActive).ToList();
        var today = Today;
        var windowEnd = today.AddDays(UpcomingWindowDays);

        var monthly = active.Sum(t => t.MonthlyEquivalent);
        var lifetime = active.Where(t => t.BillingCycle == BillingCycle.Lifetime).Sum(t => t.BillingAmount);

        var upcoming = active
            .SelectMany(t => BillingCycles.ChargesBetween(t.BillingCycle, t.BillingStartDate, today, windowEnd)
                .Select(date => new UpcomingChargeDto(t.Id, t.Name, date, t.BillingAmount, t.BillingCycle)))
            .Where(c => c.Amount > 0)
            .OrderBy(c => c.Date)
            .ThenByDescending(c => c.Amount)
            .ToList();

        var byCycle = Enum.GetValues<BillingCycle>()
            .Select(cycle =>
            {
                var group = active.Where(t => t.BillingCycle == cycle).ToList();
                return new CycleBreakdownDto(cycle, group.Count, group.Sum(t => t.MonthlyEquivalent));
            })
            .ToList();

        var firstMonth = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-(SignupMonths - 1));
        var signups = Enumerable.Range(0, SignupMonths)
            .Select(i =>
            {
                var month = firstMonth.AddMonths(i);
                var created = tenants.Where(t => t.CreatedAtUtc.UtcDateTime.Year == month.Year && t.CreatedAtUtc.UtcDateTime.Month == month.Month).ToList();
                return new SignupMonthDto(
                    month.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                    created.Count,
                    created.Where(t => t.IsActive).Sum(t => t.MonthlyEquivalent));
            })
            .ToList();

        var statements = await StatementsAsync(tenants, ct);
        var since = today.AddDays(-30);
        var collected = await db.TenantPayments.AsNoTracking()
            .Where(p => p.VoidedAtUtc == null && p.PaidOn >= since && p.PaidOn <= today)
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
        var withBalance = statements.Values.Where(s => s.Balance > 0).ToList();

        return new PlatformOverviewDto(
            tenants.Count,
            active.Count,
            tenants.Count - active.Count,
            monthly,
            monthly * 12,
            lifetime,
            upcoming.Sum(c => c.Amount),
            active.Sum(t => employees.GetValueOrDefault(t.Id)),
            options.Value.Currency,
            collected,
            withBalance.Sum(s => s.Balance),
            withBalance.Count,
            byCycle,
            upcoming.Take(UpcomingListSize).ToList(),
            signups);
    }

    public async Task<Result<IReadOnlyList<TenantRowDto>>> ListTenantsAsync(CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        var tenants = await db.Tenants.IgnoreQueryFilters().AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct);
        var employees = await ActiveEmployeesByTenantAsync(ct);
        var admins = await AdminEmailsByTenantAsync(ct);
        var statements = await StatementsAsync(tenants, ct);

        IReadOnlyList<TenantRowDto> rows = tenants
            .Select(t => ToRow(t, employees.GetValueOrDefault(t.Id), admins.GetValueOrDefault(t.Id), statements[t.Id].Balance))
            .ToList();
        return Result<IReadOnlyList<TenantRowDto>>.Success(rows);
    }

    public async Task<Result<TenantRowDto>> CreateTenantAsync(CreateTenantCommand command, CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        var now = clock.GetUtcNow();
        var created = Tenant.Create(command.Name, command.TimeZoneId, now, command.BillingCycle, command.BillingAmount, command.BillingStartDate);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        var adminEmail = command.AdminEmail.Trim().ToLowerInvariant();
        var canCreate = await auth.CanCreateUserAsync(adminEmail, command.AdminPassword, ct);
        if (canCreate.IsFailure)
        {
            return canCreate.Error!;
        }

        var tenant = created.Value;
        await db.AllowCrossTenantWritesAsync(ct);

        // Empresa, historial y administrador se crean en una sola transacción: o se crean todos o ninguno.
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);

            db.Tenants.Add(tenant);
            db.BillingChanges.Add(tenant.RecordInitialBilling(currentUser.UserId, now));
            db.AuditEntries.Add(Audit(tenant.Id, "Created", $"Alta con cobro {Describe(tenant.BillingCycle, tenant.BillingAmount)}", now));
            await db.SaveChangesAsync(ct);

            var admin = await auth.CreateUserAsync(new NewUser(tenant.Id, adminEmail, command.AdminPassword, Roles.Admin, null, MustChangePassword: true), ct);
            if (admin.IsFailure)
            {
                await transaction.RollbackAsync(ct);
                db.ChangeTracker.Clear();
                return Result<TenantRowDto>.Failure(admin.Error!);
            }

            await transaction.CommitAsync(ct);
            var balance = BillingLedger.Statement([], [], tenant, Today).Balance;
            return Result<TenantRowDto>.Success(ToRow(tenant, 0, adminEmail, balance));
        });
    }

    public async Task<Result<TenantRowDto>> UpdateTenantAsync(Guid tenantId, UpdateTenantCommand command, CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        var tenant = await FindAsync(tenantId, ct);
        if (tenant is null)
        {
            return TenantNotFound;
        }

        var previousName = tenant.Name;
        var renamed = tenant.Rename(command.Name);
        if (renamed.IsFailure)
        {
            return renamed.Error!;
        }

        if (previousName != tenant.Name)
        {
            await db.AllowCrossTenantWritesAsync(ct);
            db.AuditEntries.Add(Audit(tenant.Id, "Renamed", $"Nombre: {previousName} → {tenant.Name}", clock.GetUtcNow()));
            await db.SaveChangesAsync(ct);
        }

        return await RowAsync(tenant, ct);
    }

    public async Task<Result<TenantRowDto>> ChangeBillingAsync(Guid tenantId, ChangeBillingCommand command, CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        var tenant = await FindAsync(tenantId, ct);
        if (tenant is null)
        {
            return TenantNotFound;
        }

        var now = clock.GetUtcNow();
        var before = Describe(tenant.BillingCycle, tenant.BillingAmount);
        var change = tenant.ChangeBilling(command.BillingCycle, command.BillingAmount, command.EffectiveFrom, command.Reason, currentUser.UserId, now);
        if (change.IsFailure)
        {
            return change.Error!;
        }

        await db.AllowCrossTenantWritesAsync(ct);
        db.BillingChanges.Add(change.Value);
        db.AuditEntries.Add(Audit(
            tenant.Id,
            "BillingChanged",
            $"Cobro: {before} → {Describe(tenant.BillingCycle, tenant.BillingAmount)} desde {command.EffectiveFrom:yyyy-MM-dd}",
            now));
        await db.SaveChangesAsync(ct);

        return await RowAsync(tenant, ct);
    }

    public async Task<Result<IReadOnlyList<BillingChangeDto>>> BillingHistoryAsync(Guid tenantId, CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        if (!await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Id == tenantId, ct))
        {
            return TenantNotFound;
        }

        var changes = await db.BillingChanges.AsNoTracking()
            .Where(c => c.TenantId == tenantId)
            .OrderByDescending(c => c.ChangedAtUtc)
            .ToListAsync(ct);

        var userIds = changes.Where(c => c.ChangedByUserId != null).Select(c => c.ChangedByUserId!.Value).Distinct().ToList();
        var emails = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Email, ct);

        IReadOnlyList<BillingChangeDto> history = changes
            .Select(c => new BillingChangeDto(
                c.Id,
                c.PreviousCycle,
                c.PreviousAmount,
                c.NewCycle,
                c.NewAmount,
                c.EffectiveFrom,
                c.Reason,
                c.ChangedByUserId is { } id ? emails.GetValueOrDefault(id) : null,
                c.ChangedAtUtc))
            .ToList();
        return Result<IReadOnlyList<BillingChangeDto>>.Success(history);
    }

    public async Task<Result<TenantRowDto>> SetActiveAsync(Guid tenantId, bool active, CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        var tenant = await FindAsync(tenantId, ct);
        if (tenant is null)
        {
            return TenantNotFound;
        }

        if (tenant.IsActive == active)
        {
            return await RowAsync(tenant, ct);
        }

        var now = clock.GetUtcNow();
        if (active)
        {
            tenant.Activate();
        }
        else
        {
            tenant.Suspend(now);

            // Se cierran las sesiones abiertas de la empresa. Los tokens de acceso vigentes expiran en minutos.
            var userIds = db.Users.Where(u => u.TenantId == tenantId).Select(u => u.Id);
            var sessions = await db.RefreshTokens.Where(t => userIds.Contains(t.UserId) && t.RevokedAtUtc == null).ToListAsync(ct);
            foreach (var session in sessions)
            {
                session.RevokedAtUtc = now;
            }
        }

        await db.AllowCrossTenantWritesAsync(ct);
        db.AuditEntries.Add(Audit(tenant.Id, active ? "Activated" : "Suspended", null, now));
        await db.SaveChangesAsync(ct);

        return await RowAsync(tenant, ct);
    }

    public async Task<Result<PlatformActivityDto>> ActivityAsync(CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        // Solo agregados por empresa: conteos y fechas, nunca empleados, ubicaciones ni horarios individuales.
        var now = clock.GetUtcNow();
        var since24h = now.AddHours(-24);
        var since7d = now.AddDays(-7);
        var events = db.AccessEvents.IgnoreQueryFilters().AsNoTracking();

        var last24 = await events.Where(e => e.OccurredAtUtc >= since24h && e.OccurredAtUtc <= now)
            .GroupBy(e => e.TenantId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var last7 = await events.Where(e => e.OccurredAtUtc >= since7d && e.OccurredAtUtc <= now)
            .GroupBy(e => e.TenantId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var lastEvent = await events.Where(e => e.OccurredAtUtc <= now)
            .GroupBy(e => e.TenantId).Select(g => new { g.Key, Last = g.Max(e => e.OccurredAtUtc) })
            .ToDictionaryAsync(x => x.Key, x => (DateTimeOffset?)x.Last, ct);
        var lastSeal = await db.IntegritySeals.IgnoreQueryFilters().AsNoTracking()
            .GroupBy(s => s.TenantId).Select(g => new { g.Key, Last = g.Max(s => s.Date) })
            .ToDictionaryAsync(x => x.Key, x => (DateOnly?)x.Last, ct);

        var users = await db.Users.AsNoTracking()
            .Where(u => u.TenantId != null && u.IsActive)
            .GroupBy(u => u.TenantId!.Value).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        // Personas con al menos una sesión vigente (no tokens: una persona puede tener varios dispositivos).
        var sessionRows = await (
                from token in db.RefreshTokens.AsNoTracking()
                join user in db.Users.AsNoTracking() on token.UserId equals user.Id
                where token.RevokedAtUtc == null && token.ExpiresAtUtc > now && user.TenantId != null
                select new { TenantId = user.TenantId!.Value, token.UserId })
            .Distinct()
            .ToListAsync(ct);
        var sessions = sessionRows.GroupBy(r => r.TenantId).ToDictionary(g => g.Key, g => g.Count());

        // Serie diaria (UTC) de las últimas dos semanas: una consulta por rango para aprovechar el índice por fecha.
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var daily = new List<DailyActivityDto>(ActivityDays);
        for (var i = ActivityDays - 1; i >= 0; i--)
        {
            var day = today.AddDays(-i);
            var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var end = start.AddDays(1);
            daily.Add(new DailyActivityDto(day, await events.CountAsync(e => e.OccurredAtUtc >= start && e.OccurredAtUtc < end, ct)));
        }

        var tenants = await db.Tenants.IgnoreQueryFilters().AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct);
        var employees = await ActiveEmployeesByTenantAsync(ct);
        var rows = tenants
            .Select(t => new TenantActivityDto(
                t.Id,
                t.Name,
                t.IsActive,
                employees.GetValueOrDefault(t.Id),
                users.GetValueOrDefault(t.Id),
                sessions.GetValueOrDefault(t.Id),
                last24.GetValueOrDefault(t.Id),
                last7.GetValueOrDefault(t.Id),
                lastEvent.GetValueOrDefault(t.Id),
                lastSeal.GetValueOrDefault(t.Id)))
            .OrderByDescending(r => r.Events7Days)
            .ThenBy(r => r.TenantName)
            .ToList();

        return new PlatformActivityDto(
            last24.Values.Sum(),
            last7.Values.Sum(),
            sessions.Values.Sum(),
            users.Values.Sum(),
            daily,
            rows);
    }

    public async Task<Result<IReadOnlyList<PlatformAuditDto>>> AuditAsync(int take, CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        take = Math.Clamp(take, 1, MaxAuditEntries);
        var entries = await db.AuditEntries.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.EntityName == "Tenant")
            .OrderByDescending(a => a.OccurredAtUtc)
            .Take(take)
            .ToListAsync(ct);

        var tenantIds = entries.Select(e => e.TenantId).Distinct().ToList();
        var names = await db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .Where(t => tenantIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        var userIds = entries.Where(e => e.UserId != null).Select(e => e.UserId!.Value).Distinct().ToList();
        var emails = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Email, ct);

        IReadOnlyList<PlatformAuditDto> rows = entries
            .Select(e => new PlatformAuditDto(
                e.Id,
                e.TenantId,
                names.GetValueOrDefault(e.TenantId) ?? "Empresa eliminada",
                e.Action,
                e.Details,
                e.UserId is { } id ? emails.GetValueOrDefault(id) : null,
                e.IpAddress,
                e.OccurredAtUtc))
            .ToList();
        return Result<IReadOnlyList<PlatformAuditDto>>.Success(rows);
    }

    public async Task<Result<SystemHealthDto>> HealthAsync(CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        var online = false;
        double latency = 0;
        string? version = null;
        long? size = null;
        var applied = 0;
        var pending = 0;
        string? lastMigration = null;
        var forcedRls = 0;

        try
        {
            var watch = Stopwatch.StartNew();
            await db.Database.ExecuteSqlRawAsync("SELECT 1", ct);
            watch.Stop();
            latency = Math.Round(watch.Elapsed.TotalMilliseconds, 1);
            online = true;

            version = await db.Database.SqlQueryRaw<string>("SELECT split_part(version(), ',', 1) AS \"Value\"").SingleAsync(ct);
            size = await db.Database.SqlQueryRaw<long>("SELECT pg_database_size(current_database()) AS \"Value\"").SingleAsync(ct);
            forcedRls = await db.Database.SqlQueryRaw<int>(
                    """
                    SELECT count(*)::int AS "Value" FROM pg_class c
                    JOIN pg_namespace n ON n.oid = c.relnamespace
                    WHERE n.nspname = current_schema() AND c.relrowsecurity AND c.relforcerowsecurity
                    """)
                .SingleAsync(ct);

            var appliedList = (await db.Database.GetAppliedMigrationsAsync(ct)).ToList();
            applied = appliedList.Count;
            lastMigration = appliedList.LastOrDefault();
            pending = (await db.Database.GetPendingMigrationsAsync(ct)).Count();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            // La base no responde: se informa como fuera de línea en lugar de fallar la pantalla de salud.
            online = false;
        }

        using var process = Process.GetCurrentProcess();
        var assembly = typeof(PlatformService).Assembly;
        var appVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0]
            ?? assembly.GetName().Version?.ToString()
            ?? "—";

        return new SystemHealthDto(
            online,
            latency,
            version,
            size,
            applied,
            pending,
            lastMigration,
            forcedRls,
            appVersion,
            RuntimeInformation.FrameworkDescription,
            RuntimeInformation.OSDescription,
            hostEnvironment.EnvironmentName,
            Environment.ProcessorCount,
            process.WorkingSet64,
            new DateTimeOffset(process.StartTime.ToUniversalTime(), TimeSpan.Zero),
            clock.GetUtcNow(),
            options.Value.Currency);
    }

    /* ───────────── Pagos y estado de cuenta ───────────── */

    public async Task<Result<TenantStatementDto>> StatementAsync(Guid tenantId, CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        var tenant = await FindAsync(tenantId, ct);
        return tenant is null ? TenantNotFound : await StatementDtoAsync(tenant, ct);
    }

    public async Task<Result<TenantStatementDto>> RecordPaymentAsync(Guid tenantId, RecordPaymentCommand command, CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        var tenant = await FindAsync(tenantId, ct);
        if (tenant is null)
        {
            return TenantNotFound;
        }

        var now = clock.GetUtcNow();
        var created = TenantPayment.Create(tenant.Id, command.Amount, command.PaidOn, command.Method, command.Reference, command.Notes, currentUser.UserId, now);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        await db.AllowCrossTenantWritesAsync(ct);
        db.TenantPayments.Add(created.Value);
        db.AuditEntries.Add(Audit(
            tenant.Id,
            "PaymentRecorded",
            $"Pago de {Money(command.Amount)} del {command.PaidOn:yyyy-MM-dd} ({command.Method}){(created.Value.Reference is { } r ? $" · ref. {r}" : string.Empty)}",
            now));
        await db.SaveChangesAsync(ct);
        return await StatementDtoAsync(tenant, ct);
    }

    public async Task<Result<TenantStatementDto>> VoidPaymentAsync(Guid paymentId, VoidPaymentCommand command, CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        var payment = await db.TenantPayments.FirstOrDefaultAsync(p => p.Id == paymentId, ct);
        if (payment is null)
        {
            return Error.NotFound("payment.not_found", "El pago no existe.");
        }

        var now = clock.GetUtcNow();
        var voided = payment.Void(command.Reason, currentUser.UserId, now);
        if (voided.IsFailure)
        {
            return voided.Error!;
        }

        await db.AllowCrossTenantWritesAsync(ct);
        db.AuditEntries.Add(Audit(payment.TenantId, "PaymentVoided", $"Anulado el pago de {Money(payment.Amount)} del {payment.PaidOn:yyyy-MM-dd}: {payment.VoidReason}", now));
        await db.SaveChangesAsync(ct);

        var tenant = await FindAsync(payment.TenantId, ct);
        return tenant is null ? TenantNotFound : await StatementDtoAsync(tenant, ct);
    }

    public async Task<Result<TenantRowDto>> SetPlanAsync(Guid tenantId, SetPlanCommand command, CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        var tenant = await FindAsync(tenantId, ct);
        if (tenant is null)
        {
            return TenantNotFound;
        }

        var before = tenant.EmployeeLimit;
        var set = tenant.SetEmployeeLimit(command.EmployeeLimit);
        if (set.IsFailure)
        {
            return set.Error!;
        }

        if (before != tenant.EmployeeLimit)
        {
            await db.AllowCrossTenantWritesAsync(ct);
            db.AuditEntries.Add(Audit(tenant.Id, "PlanChanged", $"Límite de empleados: {Limit(before)} → {Limit(tenant.EmployeeLimit)}", clock.GetUtcNow()));
            await db.SaveChangesAsync(ct);
        }

        return await RowAsync(tenant, ct);

        static string Limit(int? value) => value is { } v ? v.ToString(CultureInfo.InvariantCulture) : "sin límite";
    }

    public async Task<Result<TenantRowDto>> SetSubscriptionAsync(Guid tenantId, SetSubscriptionCommand command, CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        var tenant = await FindAsync(tenantId, ct);
        if (tenant is null)
        {
            return TenantNotFound;
        }

        var now = clock.GetUtcNow();
        var today = tenant.LocalToday(now);
        var before = tenant.SubscriptionEndsOn;
        var result = command.Months is { } months
            ? tenant.ExtendSubscription(months, today)
            : tenant.SetSubscription(command.EndsOn, today);
        if (result.IsFailure)
        {
            return result.Error!;
        }

        await db.AllowCrossTenantWritesAsync(ct);
        var notes = string.IsNullOrWhiteSpace(command.Notes) ? string.Empty : $" · {command.Notes.Trim()}";
        db.AuditEntries.Add(Audit(
            tenant.Id,
            "SubscriptionChanged",
            $"Vigencia: {Date(before)} → {Date(tenant.SubscriptionEndsOn)}{(command.Months is { } m ? $" (renovación de {m} {(m == 1 ? "mes" : "meses")})" : string.Empty)}{notes}",
            now));
        await db.SaveChangesAsync(ct);
        return await RowAsync(tenant, ct);

        static string Date(DateOnly? value) => value is { } v ? v.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "sin vencimiento";
    }

    /* ───────────── Anuncios ───────────── */

    public async Task<Result<IReadOnlyList<AnnouncementDto>>> ListAnnouncementsAsync(CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        var items = await db.Announcements.AsNoTracking().OrderByDescending(a => a.CreatedAtUtc).Take(MaxAnnouncements).ToListAsync(ct);
        var names = await TenantNamesAsync(items.Where(a => a.TenantId != null).Select(a => a.TenantId!.Value), ct);
        var now = clock.GetUtcNow();
        IReadOnlyList<AnnouncementDto> rows = items.Select(a => ToDto(a, names, now)).ToList();
        return Result<IReadOnlyList<AnnouncementDto>>.Success(rows);
    }

    public async Task<Result<AnnouncementDto>> CreateAnnouncementAsync(CreateAnnouncementCommand command, CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        if (command.TenantId is { } target && !await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Id == target, ct))
        {
            return TenantNotFound;
        }

        var now = clock.GetUtcNow();
        var created = Announcement.Create(command.Title, command.Message, command.Severity, command.TenantId, command.StartsAtUtc, command.EndsAtUtc, currentUser.UserId, now);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        db.Announcements.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var names = await TenantNamesAsync(command.TenantId is { } id ? [id] : [], ct);
        return ToDto(created.Value, names, now);
    }

    public async Task<Result<AnnouncementDto>> ArchiveAnnouncementAsync(Guid announcementId, CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        var announcement = await db.Announcements.FirstOrDefaultAsync(a => a.Id == announcementId, ct);
        if (announcement is null)
        {
            return Error.NotFound("announcement.not_found", "El anuncio no existe.");
        }

        var now = clock.GetUtcNow();
        announcement.Archive(now);
        await db.SaveChangesAsync(ct);
        var names = await TenantNamesAsync(announcement.TenantId is { } id ? [id] : [], ct);
        return ToDto(announcement, names, now);
    }

    /* ───────────── Avisos automáticos ───────────── */

    public async Task<Result<IReadOnlyList<PlatformAlertDto>>> AlertsAsync(CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        return Result<IReadOnlyList<PlatformAlertDto>>.Success(await ComputeAlertsAsync(ct));
    }

    /// <summary>Correos de los super administradores activos (destinatarios del resumen diario).</summary>
    internal async Task<IReadOnlyList<string>> SuperAdminEmailsAsync(CancellationToken ct) =>
        await (
                from user in db.Users.AsNoTracking()
                join userRole in db.UserRoles on user.Id equals userRole.UserId
                join role in db.Roles on userRole.RoleId equals role.Id
                where role.Name == Roles.SuperAdmin && user.IsActive && user.Email != null
                select user.Email!)
            .Distinct()
            .ToListAsync(ct);

    /// <summary>
    /// Calcula los avisos sin verificar el rol de la petición: solo lo usan <see cref="AlertsAsync"/> (que sí lo
    /// verifica) y el proceso del resumen diario, que corre en el servidor sin usuario.
    /// </summary>
    internal async Task<IReadOnlyList<PlatformAlertDto>> ComputeAlertsAsync(CancellationToken ct)
    {
        await db.EnterPlatformScopeAsync(ct);
        var now = clock.GetUtcNow();
        var today = Today;
        var tenants = await db.Tenants.IgnoreQueryFilters().AsNoTracking().ToListAsync(ct);
        var statements = await StatementsAsync(tenants, ct);
        var employees = await ActiveEmployeesByTenantAsync(ct);
        var events = db.AccessEvents.IgnoreQueryFilters().AsNoTracking();
        var lastEvent = await events.Where(e => e.OccurredAtUtc <= now)
            .GroupBy(e => e.TenantId).Select(g => new { g.Key, Last = g.Max(e => e.OccurredAtUtc) })
            .ToDictionaryAsync(x => x.Key, x => x.Last, ct);
        var lastSeal = await db.IntegritySeals.IgnoreQueryFilters().AsNoTracking()
            .GroupBy(s => s.TenantId).Select(g => new { g.Key, Last = g.Max(s => s.Date) })
            .ToDictionaryAsync(x => x.Key, x => x.Last, ct);

        var alerts = new List<PlatformAlertDto>();
        foreach (var t in tenants.Where(t => t.IsActive))
        {
            var balance = statements[t.Id].Balance;
            if (balance > 0)
            {
                alerts.Add(new PlatformAlertDto("balance_due", AlertSeverity.Critical, t.Id, t.Name, "Saldo pendiente", $"Debe {Money(balance)} según su esquema de cobro."));
            }

            if (t.BillingAmount > 0 && t.NextChargeDate(today) is { } next && next <= today.AddDays(ChargeSoonDays))
            {
                var when = next == today ? "hoy" : next == today.AddDays(1) ? "mañana" : $"el {next:dd/MM}";
                alerts.Add(new PlatformAlertDto("charge_soon", AlertSeverity.Info, t.Id, t.Name, "Cobro próximo", $"Le toca pagar {Money(t.BillingAmount)} {when}."));
            }

            var active = employees.GetValueOrDefault(t.Id);
            if (t.EmployeeLimit is { } limit)
            {
                if (active >= limit)
                {
                    alerts.Add(new PlatformAlertDto("plan_full", AlertSeverity.Critical, t.Id, t.Name, "Plan lleno", $"Tiene {active} de {limit} empleados: ya no puede dar más altas."));
                }
                else if (active >= Math.Ceiling(limit * PlanNearRatio))
                {
                    alerts.Add(new PlatformAlertDto("plan_near", AlertSeverity.Warning, t.Id, t.Name, "Cerca del límite del plan", $"Tiene {active} de {limit} empleados."));
                }
            }

            if (lastEvent.TryGetValue(t.Id, out var last))
            {
                if (now - last > TimeSpan.FromDays(IdleDays))
                {
                    alerts.Add(new PlatformAlertDto("idle", AlertSeverity.Warning, t.Id, t.Name, "Dejó de registrar", $"Su último registro fue hace {(int)(now - last).TotalDays} días."));
                }

                // El sello diario cubre el día anterior: si hay registros recientes y el último sello es viejo, el proceso no está corriendo.
                var sealDate = lastSeal.TryGetValue(t.Id, out var s) ? s : (DateOnly?)null;
                if (now - last <= TimeSpan.FromDays(IdleDays) && (sealDate is null || sealDate < today.AddDays(-SealLateDays)))
                {
                    alerts.Add(new PlatformAlertDto("seal_late", AlertSeverity.Warning, t.Id, t.Name, "Sellos de integridad atrasados",
                        sealDate is { } d ? $"El último sello es del {d:dd/MM/yyyy}." : "Aún no tiene sellos de integridad."));
                }
            }
            else if (now - t.CreatedAtUtc > TimeSpan.FromDays(IdleDays))
            {
                alerts.Add(new PlatformAlertDto("no_activity", AlertSeverity.Info, t.Id, t.Name, "Sin registros desde su alta", $"Se dio de alta hace {(int)(now - t.CreatedAtUtc).TotalDays} días y aún no registra asistencia."));
            }
        }

        var pending = (await db.Database.GetPendingMigrationsAsync(ct)).Count();
        if (pending > 0)
        {
            alerts.Add(new PlatformAlertDto("migrations_pending", AlertSeverity.Critical, null, null, "Migraciones pendientes", $"La base tiene {pending} migraciones sin aplicar."));
        }

        return alerts
            .OrderByDescending(a => a.Severity)
            .ThenBy(a => a.TenantName, StringComparer.CurrentCulture)
            .ToList();
    }

    /* ───────────── Apoyo ───────────── */

    /// <summary>
    /// Estado de cuenta de cada empresa. Mientras está suspendida no se le generan cobros nuevos.
    /// </summary>
    private async Task<Dictionary<Guid, AccountStatement>> StatementsAsync(IReadOnlyCollection<Tenant> tenants, CancellationToken ct)
    {
        var ids = tenants.Select(t => t.Id).ToList();
        var history = (await db.BillingChanges.AsNoTracking().Where(c => ids.Contains(c.TenantId)).ToListAsync(ct)).ToLookup(c => c.TenantId);
        var payments = (await db.TenantPayments.AsNoTracking().Where(p => ids.Contains(p.TenantId)).ToListAsync(ct)).ToLookup(p => p.TenantId);
        return tenants.ToDictionary(t => t.Id, t => BillingLedger.Statement(history[t.Id], payments[t.Id], t, StatementDate(t)));
    }

    private DateOnly StatementDate(Tenant tenant)
    {
        if (tenant.IsActive || tenant.SuspendedAtUtc is not { } suspended)
        {
            return Today;
        }

        var suspendedOn = DateOnly.FromDateTime(suspended.UtcDateTime);
        return suspendedOn < Today ? suspendedOn : Today;
    }

    private async Task<TenantStatementDto> StatementDtoAsync(Tenant tenant, CancellationToken ct)
    {
        var history = await db.BillingChanges.AsNoTracking().Where(c => c.TenantId == tenant.Id).ToListAsync(ct);
        var payments = await db.TenantPayments.AsNoTracking()
            .Where(p => p.TenantId == tenant.Id)
            .OrderByDescending(p => p.PaidOn).ThenByDescending(p => p.RecordedAtUtc)
            .ToListAsync(ct);
        var statement = BillingLedger.Statement(history, payments, tenant, StatementDate(tenant));

        var userIds = payments.Where(p => p.RecordedByUserId != null).Select(p => p.RecordedByUserId!.Value).Distinct().ToList();
        var emails = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Email, ct);

        return new TenantStatementDto(
            tenant.Id,
            tenant.Name,
            statement.Expected,
            statement.Paid,
            statement.Balance,
            tenant.IsActive ? tenant.NextChargeDate(Today) : null,
            statement.Charges.OrderByDescending(c => c.Date).Select(c => new ExpectedChargeDto(c.Date, c.Amount, c.Cycle)).ToList(),
            payments.Select(p => new PaymentDto(
                p.Id,
                p.Amount,
                p.PaidOn,
                p.Method,
                p.Reference,
                p.Notes,
                p.RecordedByUserId is { } id ? emails.GetValueOrDefault(id) : null,
                p.RecordedAtUtc,
                p.IsVoided,
                p.VoidReason,
                p.VoidedAtUtc)).ToList());
    }

    private async Task<Dictionary<Guid, string>> TenantNamesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return list.Count == 0
            ? []
            : await db.Tenants.IgnoreQueryFilters().AsNoTracking().Where(t => list.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, ct);
    }

    private static AnnouncementDto ToDto(Announcement a, IReadOnlyDictionary<Guid, string> names, DateTimeOffset now) => new(
        a.Id,
        a.Title,
        a.Message,
        a.Severity,
        a.TenantId,
        a.TenantId is { } id ? names.GetValueOrDefault(id) : null,
        a.StartsAtUtc,
        a.EndsAtUtc,
        a.CreatedAtUtc,
        a.ArchivedAtUtc,
        a.IsVisible(now));

    private string Money(decimal amount) => $"{amount.ToString("N2", CultureInfo.InvariantCulture)} {options.Value.Currency}";

    private Task<Tenant?> FindAsync(Guid tenantId, CancellationToken ct) =>
        db.Tenants.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == tenantId, ct);

    private async Task<Result<TenantRowDto>> RowAsync(Tenant tenant, CancellationToken ct)
    {
        var employees = await db.Employees.IgnoreQueryFilters().CountAsync(e => e.TenantId == tenant.Id && e.IsActive, ct);
        var admins = await AdminEmailsByTenantAsync(ct);
        var statements = await StatementsAsync([tenant], ct);
        return ToRow(tenant, employees, admins.GetValueOrDefault(tenant.Id), statements[tenant.Id].Balance);
    }

    private TenantRowDto ToRow(Tenant t, int activeEmployees, string? adminEmail, decimal balance) => new(
        t.Id,
        t.Name,
        t.TimeZoneId,
        t.BillingCycle,
        t.BillingAmount,
        t.MonthlyEquivalent,
        t.BillingStartDate,
        t.IsActive ? t.NextChargeDate(Today) : null,
        t.IsActive,
        activeEmployees,
        adminEmail,
        t.CreatedAtUtc,
        t.SuspendedAtUtc,
        t.EmployeeLimit,
        balance,
        t.SubscriptionEndsOn,
        t.SubscriptionStateOn(t.LocalToday(clock.GetUtcNow())),
        t.SubscriptionDaysLeft(t.LocalToday(clock.GetUtcNow())));

    private async Task<Dictionary<Guid, int>> ActiveEmployeesByTenantAsync(CancellationToken ct) =>
        await db.Employees.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.IsActive)
            .GroupBy(e => e.TenantId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

    /// <summary>Correo del primer administrador de cada empresa (el creado al dar de alta la empresa).</summary>
    private async Task<Dictionary<Guid, string?>> AdminEmailsByTenantAsync(CancellationToken ct)
    {
        var rows = await (
                from user in db.Users.AsNoTracking()
                join userRole in db.UserRoles on user.Id equals userRole.UserId
                join role in db.Roles on userRole.RoleId equals role.Id
                where role.Name == Roles.Admin && user.TenantId != null
                orderby user.CreatedAtUtc
                select new { TenantId = user.TenantId!.Value, user.Email })
            .ToListAsync(ct);

        return rows.GroupBy(r => r.TenantId).ToDictionary(g => g.Key, g => (string?)g.First().Email);
    }

    private AuditEntry Audit(Guid tenantId, string action, string? details, DateTimeOffset now) =>
        AuditEntry.Create(tenantId, currentUser.UserId, action, "Tenant", tenantId.ToString(), details, currentUser.IpAddress, now);

    private string Describe(BillingCycle cycle, decimal amount) =>
        $"{cycle} {amount.ToString("0.00", CultureInfo.InvariantCulture)} {options.Value.Currency}";
}
