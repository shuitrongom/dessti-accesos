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
    Microsoft.AspNetCore.Identity.UserManager<Identity.AppUser> users,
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
        var lifetimes = CompaniesByGroup(tenants);

        var monthly = active.Sum(t => EffectiveMonthly(t, lifetimes, today));
        var lifetime = active.Where(t => t.BillingCycle == BillingCycle.Lifetime).Sum(t => t.ChargeAmount(t.BillingAmount, Billable(t, lifetimes, today)));

        var upcoming = active
            .SelectMany(t => BillingCycles.ChargesBetween(t.BillingCycle, t.BillingStartDate, today, windowEnd)
                .Select(date => new UpcomingChargeDto(t.Id, t.Name, date, t.ChargeAmount(t.BillingAmount, Billable(t, lifetimes, today)), t.BillingCycle)))
            .Where(c => c.Amount > 0)
            .OrderBy(c => c.Date)
            .ThenByDescending(c => c.Amount)
            .ToList();

        var byCycle = Enum.GetValues<BillingCycle>()
            .Select(cycle =>
            {
                var group = active.Where(t => t.BillingCycle == cycle).ToList();
                return new CycleBreakdownDto(cycle, group.Count, group.Sum(t => EffectiveMonthly(t, lifetimes, today)));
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
                    created.Where(t => t.IsActive).Sum(t => EffectiveMonthly(t, lifetimes, today)));
            })
            .ToList();

        var statements = await StatementsAsync(tenants, ct);
        var since = today.AddDays(-30);
        var collected = await db.TenantPayments.AsNoTracking()
            .Where(p => p.VoidedAtUtc == null && p.PaidOn >= since && p.PaidOn <= today)
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
        var withBalance = statements.Values.Where(s => s.Balance > 0).ToList();

        // Se cuentan cuentas comerciales (empresas independientes y grupos), no las empresas dentro de un grupo.
        var accounts = tenants.Where(t => t.ParentTenantId is null).ToList();
        return new PlatformOverviewDto(
            accounts.Count,
            accounts.Count(t => t.IsActive),
            accounts.Count(t => !t.IsActive),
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

        // Solo cuentas comerciales: empresas independientes y grupos. Las empresas de un grupo se administran desde el grupo.
        var all = await db.Tenants.IgnoreQueryFilters().AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct);
        var tenants = all.Where(t => t.ParentTenantId is null).ToList();
        var companiesByGroup = all.Where(t => t.ParentTenantId is not null).GroupBy(t => t.ParentTenantId!.Value).ToDictionary(g => g.Key, g => g.Select(t => t.Id).ToList());
        var lifetimes = CompaniesByGroup(all);
        var today = Today;
        var employees = await ActiveEmployeesByTenantAsync(ct);
        var admins = await AdminEmailsByTenantAsync(ct);
        var statements = await StatementsAsync(tenants, ct);

        IReadOnlyList<TenantRowDto> rows = tenants
            .Select(t =>
            {
                var companies = companiesByGroup.GetValueOrDefault(t.Id) ?? [];
                var people = employees.GetValueOrDefault(t.Id) + companies.Sum(id => employees.GetValueOrDefault(id));
                return WithGroupBilling(ToRow(t, people, admins.GetValueOrDefault(t.Id), statements[t.Id].Balance), t, lifetimes, today) with { Companies = companies.Count };
            })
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
        if (command.IsGroup)
        {
            tenant.MarkAsGroup();
            var limit = tenant.SetMaxCompanies(command.MaxCompanies);
            if (limit.IsFailure)
            {
                return limit.Error!;
            }
        }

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

            // Grupo: su administrador también administra el grupo (crea empresas y entra a cada una).
            if (tenant.IsGroup && await users.FindByIdAsync(admin.Value.ToString()) is { } groupAdmin)
            {
                var added = await users.AddToRoleAsync(groupAdmin, Roles.GroupAdmin);
                if (!added.Succeeded)
                {
                    await transaction.RollbackAsync(ct);
                    db.ChangeTracker.Clear();
                    return Result<TenantRowDto>.Failure(new Error("group.role_missing", "No existe el rol de administrador de grupo. Aplica el script de la versión."));
                }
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

    public async Task<Result<TenantStatementDto>> RecordChargeAsync(Guid tenantId, RecordChargeCommand command, CancellationToken ct)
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

        // Las empresas de un grupo no se cobran por separado: el cargo va al grupo.
        if (tenant.ParentTenantId is not null)
        {
            return Error.Conflict("charge.company_in_group", "Esta empresa pertenece a un grupo: registra el cargo en el grupo.");
        }

        var now = clock.GetUtcNow();
        var created = TenantCharge.Create(tenant.Id, command.Concept, command.Amount, command.ChargedOn, currentUser.UserId, now);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        await db.AllowCrossTenantWritesAsync(ct);
        db.TenantCharges.Add(created.Value);
        db.AuditEntries.Add(Audit(tenant.Id, "ChargeRecorded", $"Cargo de {Money(command.Amount)} del {command.ChargedOn:yyyy-MM-dd}: {created.Value.Concept}", now));
        await db.SaveChangesAsync(ct);
        return await StatementDtoAsync(tenant, ct);
    }

    public async Task<Result<TenantStatementDto>> VoidChargeAsync(Guid chargeId, VoidPaymentCommand command, CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        var charge = await db.TenantCharges.FirstOrDefaultAsync(c => c.Id == chargeId, ct);
        if (charge is null)
        {
            return Error.NotFound("charge.not_found", "El cargo no existe.");
        }

        var now = clock.GetUtcNow();
        var voided = charge.Void(command.Reason, currentUser.UserId, now);
        if (voided.IsFailure)
        {
            return voided.Error!;
        }

        await db.AllowCrossTenantWritesAsync(ct);
        db.AuditEntries.Add(Audit(charge.TenantId, "ChargeVoided", $"Anulado el cargo «{charge.Concept}» de {Money(charge.Amount)}: {charge.VoidReason}", now));
        await db.SaveChangesAsync(ct);

        var tenant = await FindAsync(charge.TenantId, ct);
        return tenant is null ? TenantNotFound : await StatementDtoAsync(tenant, ct);
    }

    /* ───────────── Soporte a administradores ───────────── */

    public async Task<Result<IReadOnlyList<TenantAdminDto>>> ListAdminsAsync(Guid tenantId, CancellationToken ct)
    {
        if (!await AuthorizeAsync(ct))
        {
            return Forbidden;
        }

        var tenant = await FindAsync(tenantId, ct);
        return tenant is null ? TenantNotFound : Result<IReadOnlyList<TenantAdminDto>>.Success(await AdminsOfAsync(tenant, ct));
    }

    public async Task<Result<IReadOnlyList<TenantAdminDto>>> UnlockAdminAsync(Guid tenantId, Guid userId, CancellationToken ct)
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

        var user = await AdminAccountAsync(tenant, userId, ct);
        if (user is null)
        {
            return AdminNotFound;
        }

        await db.AllowCrossTenantWritesAsync(ct);
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        db.AuditEntries.Add(Audit(tenant.Id, "AdminUnlocked", $"Cuenta desbloqueada por soporte: {user.Email}", clock.GetUtcNow()));
        await db.SaveChangesAsync(ct);
        return Result<IReadOnlyList<TenantAdminDto>>.Success(await AdminsOfAsync(tenant, ct));
    }

    public async Task<Result<TemporaryPasswordDto>> ResetAdminPasswordAsync(Guid tenantId, Guid userId, CancellationToken ct)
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

        var user = await AdminAccountAsync(tenant, userId, ct);
        if (user is null)
        {
            return AdminNotFound;
        }

        await db.AllowCrossTenantWritesAsync(ct);
        var password = TemporaryPassword();
        var set = await auth.SetTemporaryPasswordForUserAsync(user.Id, password, ct);
        if (set.IsFailure)
        {
            return set.Error!;
        }

        db.AuditEntries.Add(Audit(tenant.Id, "AdminPasswordReset", $"Contraseña temporal asignada por soporte: {user.Email}", clock.GetUtcNow()));
        await db.SaveChangesAsync(ct);
        return new TemporaryPasswordDto(user.Email ?? string.Empty, password);
    }

    private static readonly Error AdminNotFound = Error.NotFound("admin.not_found", "El administrador no pertenece a esta cuenta.");

    /// <summary>Empresas que abarca una cuenta: ella misma y, si es grupo, sus empresas.</summary>
    private async Task<Dictionary<Guid, string>> AccountTenantsAsync(Tenant tenant, CancellationToken ct)
    {
        var names = new Dictionary<Guid, string> { [tenant.Id] = tenant.Name };
        if (tenant.IsGroup)
        {
            var companies = await db.Tenants.IgnoreQueryFilters().AsNoTracking()
                .Where(t => t.ParentTenantId == tenant.Id)
                .Select(t => new { t.Id, t.Name })
                .ToListAsync(ct);
            foreach (var c in companies)
            {
                names[c.Id] = c.Name;
            }
        }

        return names;
    }

    private async Task<IReadOnlyList<TenantAdminDto>> AdminsOfAsync(Tenant tenant, CancellationToken ct)
    {
        var names = await AccountTenantsAsync(tenant, ct);
        var ids = names.Keys.ToList();
        var rows = await (
                from user in db.Users.AsNoTracking()
                join userRole in db.UserRoles on user.Id equals userRole.UserId
                join role in db.Roles on userRole.RoleId equals role.Id
                where role.Name == Roles.Admin && user.TenantId != null && ids.Contains(user.TenantId.Value)
                select user)
            .ToListAsync(ct);
        var groupAdminRoleId = await db.Roles.Where(r => r.Name == Roles.GroupAdmin).Select(r => r.Id).FirstOrDefaultAsync(ct);
        var userIds = rows.Select(u => u.Id).ToList();
        var groupAdmins = (await db.UserRoles.AsNoTracking().Where(ur => ur.RoleId == groupAdminRoleId && userIds.Contains(ur.UserId)).Select(ur => ur.UserId).ToListAsync(ct)).ToHashSet();
        var now = clock.GetUtcNow();

        return rows
            .Select(u => new TenantAdminDto(
                u.Id,
                u.Email ?? string.Empty,
                u.TenantId!.Value,
                names.GetValueOrDefault(u.TenantId.Value, string.Empty),
                groupAdmins.Contains(u.Id),
                u.IsActive,
                u.LockoutEnd is { } end && end > now,
                u.LockoutEnd is { } until && until > now ? until : null,
                u.AccessFailedCount,
                u.MustChangePassword))
            .OrderByDescending(a => a.TenantId == tenant.Id)
            .ThenBy(a => a.TenantName, StringComparer.CurrentCulture)
            .ThenBy(a => a.Email, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Cuenta de administrador que pertenece a la empresa (o al grupo y sus empresas). Nunca el super administrador.</summary>
    private async Task<Identity.AppUser?> AdminAccountAsync(Tenant tenant, Guid userId, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user?.TenantId is not { } userTenant)
        {
            return null;
        }

        var tenants = await AccountTenantsAsync(tenant, ct);
        return tenants.ContainsKey(userTenant) && await users.IsInRoleAsync(user, Roles.Admin) ? user : null;
    }

    /// <summary>Contraseña temporal aleatoria de 16 caracteres con mayúscula, minúscula, número y símbolo (sin caracteres confusos).</summary>
    private static string TemporaryPassword()
    {
        const string upper = "ABCDEFGHJKMNPQRSTUVWXYZ";
        const string lower = "abcdefghijkmnpqrstuvwxyz";
        const string digits = "23456789";
        const string symbols = "!@#$%*?";
        const string all = upper + lower + digits + symbols;
        var chars = new List<char>
        {
            upper[System.Security.Cryptography.RandomNumberGenerator.GetInt32(upper.Length)],
            lower[System.Security.Cryptography.RandomNumberGenerator.GetInt32(lower.Length)],
            digits[System.Security.Cryptography.RandomNumberGenerator.GetInt32(digits.Length)],
            symbols[System.Security.Cryptography.RandomNumberGenerator.GetInt32(symbols.Length)],
        };
        while (chars.Count < 16)
        {
            chars.Add(all[System.Security.Cryptography.RandomNumberGenerator.GetInt32(all.Length)]);
        }

        // Mezcla (Fisher-Yates) para que los obligatorios no queden siempre al inicio.
        for (var i = chars.Count - 1; i > 0; i--)
        {
            var j = System.Security.Cryptography.RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars.ToArray());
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
        var extra = (await db.TenantCharges.AsNoTracking().Where(c => ids.Contains(c.TenantId)).ToListAsync(ct)).ToLookup(c => c.TenantId);
        var lifetimes = await CompanyLifetimesAsync(tenants.Where(t => t.IsGroup).Select(t => t.Id).ToList(), ct);
        return tenants.ToDictionary(t => t.Id, t => BillingLedger.Statement(history[t.Id], payments[t.Id], t, StatementDate(t), lifetimes.GetValueOrDefault(t.Id), extra[t.Id]));
    }

    /// <summary>Empresas de cada grupo con su alta y suspensión, para calcular cuántas se cobran en cada corte.</summary>
    private async Task<Dictionary<Guid, List<CompanyLifetime>>> CompanyLifetimesAsync(List<Guid> groupIds, CancellationToken ct)
    {
        if (groupIds.Count == 0)
        {
            return [];
        }

        var companies = await db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.ParentTenantId != null && groupIds.Contains(t.ParentTenantId.Value))
            .ToListAsync(ct);
        return CompaniesByGroup(companies);
    }

    private static Dictionary<Guid, List<CompanyLifetime>> CompaniesByGroup(IEnumerable<Tenant> tenants) =>
        tenants
            .Where(t => t.ParentTenantId is not null)
            .GroupBy(t => t.ParentTenantId!.Value)
            .ToDictionary(
                g => g.Key,
                g => g.Select(t => new CompanyLifetime(
                    DateOnly.FromDateTime(t.CreatedAtUtc.UtcDateTime),
                    !t.IsActive && t.SuspendedAtUtc is { } s ? DateOnly.FromDateTime(s.UtcDateTime) : null)).ToList());

    /// <summary>Empresas que se cobrarían hoy (1 para una empresa independiente).</summary>
    private static int Billable(Tenant t, Dictionary<Guid, List<CompanyLifetime>> lifetimes, DateOnly date) =>
        t.IsGroup ? lifetimes.GetValueOrDefault(t.Id)?.Count(c => c.BillableOn(date)) ?? 0 : 1;

    /// <summary>Ingreso mensual equivalente: en un grupo, precio por empresa × empresas cobrables hoy.</summary>
    private static decimal EffectiveMonthly(Tenant t, Dictionary<Guid, List<CompanyLifetime>> lifetimes, DateOnly date) =>
        t.IsGroup ? t.MonthlyEquivalent * Billable(t, lifetimes, date) : t.MonthlyEquivalent;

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
        var extra = await db.TenantCharges.AsNoTracking()
            .Where(c => c.TenantId == tenant.Id)
            .OrderByDescending(c => c.ChargedOn).ThenByDescending(c => c.RecordedAtUtc)
            .ToListAsync(ct);
        var lifetimes = await CompanyLifetimesAsync(tenant.IsGroup ? [tenant.Id] : [], ct);
        var statement = BillingLedger.Statement(history, payments, tenant, StatementDate(tenant), lifetimes.GetValueOrDefault(tenant.Id), extra);

        var userIds = payments.Select(p => p.RecordedByUserId).Concat(extra.Select(c => c.RecordedByUserId))
            .Where(id => id != null).Select(id => id!.Value).Distinct().ToList();
        var emails = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Email, ct);

        return new TenantStatementDto(
            tenant.Id,
            tenant.Name,
            statement.Expected,
            statement.Paid,
            statement.Balance,
            tenant.IsActive ? tenant.NextChargeDate(Today) : null,
            statement.Charges.OrderByDescending(c => c.Date).Select(c => new ExpectedChargeDto(c.Date, c.Amount, c.Cycle, c.Units, c.UnitPrice)).ToList(),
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
                p.VoidedAtUtc)).ToList())
        {
            ExtraCharges = extra.Select(c => new ExtraChargeDto(
                c.Id,
                c.Concept,
                c.Amount,
                c.ChargedOn,
                c.RecordedByUserId is { } id ? emails.GetValueOrDefault(id) : null,
                c.RecordedAtUtc,
                c.IsVoided,
                c.VoidReason)).ToList(),
        };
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
        var lifetimes = await CompanyLifetimesAsync(tenant.IsGroup ? [tenant.Id] : [], ct);
        var companies = lifetimes.GetValueOrDefault(tenant.Id)?.Count ?? 0;
        return WithGroupBilling(ToRow(tenant, employees, admins.GetValueOrDefault(tenant.Id), statements[tenant.Id].Balance), tenant, lifetimes, Today) with { Companies = companies };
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
        t.SubscriptionDaysLeft(t.LocalToday(clock.GetUtcNow())),
        t.IsGroup);

    /// <summary>Grupo: el monto del esquema es el precio por empresa; el importe del periodo es precio × empresas cobrables hoy.</summary>
    private static TenantRowDto WithGroupBilling(TenantRowDto row, Tenant t, Dictionary<Guid, List<CompanyLifetime>> lifetimes, DateOnly today)
    {
        var billable = Billable(t, lifetimes, today);
        return row with
        {
            MaxCompanies = t.MaxCompanies,
            BillableCompanies = t.IsGroup ? billable : 0,
            PeriodAmount = t.ChargeAmount(t.BillingAmount, billable),
            MonthlyEquivalent = EffectiveMonthly(t, lifetimes, today),
        };
    }

    public async Task<Result<TenantRowDto>> SetCompanyLimitAsync(Guid tenantId, SetCompanyLimitCommand command, CancellationToken ct)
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

        if (!tenant.IsGroup)
        {
            return Error.Conflict("tenant.not_group", "Solo un grupo de empresas tiene límite de empresas.");
        }

        var before = tenant.MaxCompanies;
        var set = tenant.SetMaxCompanies(command.MaxCompanies);
        if (set.IsFailure)
        {
            return set.Error!;
        }

        await db.AllowCrossTenantWritesAsync(ct);
        db.AuditEntries.Add(Audit(tenant.Id, "CompanyLimitChanged", $"Límite de empresas: {Limit(before)} → {Limit(tenant.MaxCompanies)}", clock.GetUtcNow()));
        await db.SaveChangesAsync(ct);
        return await RowAsync(tenant, ct);

        static string Limit(int? value) => value is { } v ? v.ToString(CultureInfo.InvariantCulture) : "sin límite";
    }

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
