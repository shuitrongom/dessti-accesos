using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Groups;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Audit;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Tenants;
using Dessti.Accesos.Infrastructure.Identity;
using Dessti.Accesos.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Dessti.Accesos.Infrastructure.Platform;

/// <summary>
/// Administración de un grupo de empresas. Verifica en la base (no solo en el token) que el usuario administra el
/// grupo y, solo entonces, abre el alcance entre empresas; todas las consultas se acotan explícitamente a las
/// empresas de ese grupo.
/// </summary>
internal sealed class GroupService(
    AppDbContext db,
    UserManager<AppUser> users,
    IAuthService auth,
    ICurrentUser currentUser,
    ITemporaryPasswordGenerator passwords,
    IEmailSender email,
    IEmailComposer composer,
    IAppUrlProvider urls,
    TimeProvider clock) : IGroupService
{
    private static readonly Error Forbidden = Error.Forbidden("group.forbidden", "Solo el administrador del grupo puede realizar esta acción.");
    private static readonly Error CompanyNotFound = Error.NotFound("group.company_not_found", "La empresa no pertenece a tu grupo.");

    /// <summary>Grupo que administra el usuario actual, o null si no lo administra.</summary>
    private async Task<Tenant?> AuthorizeAsync(CancellationToken ct)
    {
        if (!currentUser.IsInRole(Roles.GroupAdmin) || currentUser.UserId is not { } userId)
        {
            return null;
        }

        var user = await users.FindByIdAsync(userId.ToString());
        if (user is not { IsActive: true, TenantId: { } groupId } || !await users.IsInRoleAsync(user, Roles.GroupAdmin))
        {
            return null;
        }

        await db.EnterPlatformScopeAsync(ct);
        var group = await db.Tenants.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == groupId && t.IsGroup, ct);
        return group is { IsActive: true } ? group : null;
    }

    public async Task<Result<GroupOverviewDto>> OverviewAsync(CancellationToken ct)
    {
        if (await AuthorizeAsync(ct) is not { } group)
        {
            return Forbidden;
        }

        var companies = await db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.ParentTenantId == group.Id)
            .OrderBy(t => t.Name)
            .ToListAsync(ct);
        var rows = await StatsAsync(companies, ct);
        var now = clock.GetUtcNow();
        var today = group.LocalToday(now);

        return new GroupOverviewDto(
            group.Id,
            group.Name,
            rows.Count,
            rows.Count(r => r.IsActive),
            rows.Sum(r => r.ActiveEmployees),
            rows.Sum(r => r.OnTimeToday),
            rows.Sum(r => r.LateToday),
            rows.Sum(r => r.AbsentToday),
            rows.Sum(r => r.Events7Days),
            rows.Sum(r => r.PendingIncidences),
            group.SubscriptionEndsOn,
            group.SubscriptionStateOn(today),
            group.SubscriptionDaysLeft(today),
            rows,
            group.MaxCompanies);
    }

    public async Task<Result<GroupCompanyDto>> CreateCompanyAsync(CreateCompanyCommand command, CancellationToken ct)
    {
        if (await AuthorizeAsync(ct) is not { } group)
        {
            return Forbidden;
        }

        var now = clock.GetUtcNow();
        var created = Tenant.CreateCompany(group, command.Name, command.TimeZoneId, command.LegalName, command.Rfc, now);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        var company = created.Value;

        // Arranca con los colores del grupo; cada empresa puede cambiarlos (y su logo) desde Parámetros.
        company.UpdateBranding(group.PrimaryColor, group.AccentColor);

        if (await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.ParentTenantId == group.Id && t.Name == company.Name, ct))
        {
            return Error.Conflict("group.company_duplicate", "Ya existe una empresa con ese nombre en tu grupo.");
        }

        var existing = await db.Tenants.IgnoreQueryFilters().CountAsync(t => t.ParentTenantId == group.Id, ct);
        var allowed = group.CanAddCompany(existing);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        var adminEmail = string.IsNullOrWhiteSpace(command.AdminEmail) ? null : command.AdminEmail.Trim().ToLowerInvariant();
        var password = adminEmail is null ? null : passwords.Generate();
        if (adminEmail is not null)
        {
            var canCreate = await auth.CanCreateUserAsync(adminEmail, password!, ct);
            if (canCreate.IsFailure)
            {
                return canCreate.Error!;
            }
        }

        await db.AllowCrossTenantWritesAsync(ct);
        var strategy = db.Database.CreateExecutionStrategy();
        var saved = await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            db.Tenants.Add(company);
            db.AuditEntries.Add(Audit(group.Id, "CompanyCreated", $"Empresa «{company.Name}» creada en el grupo", company.Id, now));
            db.AuditEntries.Add(Audit(company.Id, "Created", $"Alta dentro del grupo «{group.Name}»", company.Id, now));
            await db.SaveChangesAsync(ct);

            if (adminEmail is not null)
            {
                var admin = await auth.CreateUserAsync(new NewUser(company.Id, adminEmail, password!, Roles.Admin, null, MustChangePassword: true), ct);
                if (admin.IsFailure)
                {
                    await transaction.RollbackAsync(ct);
                    db.ChangeTracker.Clear();
                    return Result.Failure(admin.Error!);
                }
            }

            await transaction.CommitAsync(ct);
            return Result.Success();
        });

        if (saved.IsFailure)
        {
            return saved.Error!;
        }

        if (adminEmail is not null)
        {
            await email.SendAsync(composer.Welcome(adminEmail, string.Empty, company.Name, password!, urls.LoginUrl()), ct);
        }

        // La contraseña temporal también se entrega aquí (una sola vez) por si el correo no llega; al entrar se pide cambiarla.
        return (await StatsAsync([company], ct))[0] with { TemporaryPassword = password, AdminEmail = adminEmail };
    }

    public async Task<Result<GroupCompanyDto>> UpdateCompanyAsync(Guid companyId, UpdateCompanyCommand command, CancellationToken ct)
    {
        if (await AuthorizeAsync(ct) is not { } group)
        {
            return Forbidden;
        }

        var company = await db.Tenants.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == companyId && t.ParentTenantId == group.Id, ct);
        if (company is null)
        {
            return CompanyNotFound;
        }

        var renamed = company.Rename(command.Name);
        if (renamed.IsFailure)
        {
            return renamed.Error!;
        }

        var fiscal = company.SetFiscalData(command.LegalName, command.Rfc);
        if (fiscal.IsFailure)
        {
            return fiscal.Error!;
        }

        await db.AllowCrossTenantWritesAsync(ct);
        db.AuditEntries.Add(Audit(group.Id, "CompanyUpdated", $"Datos de «{company.Name}» actualizados", company.Id, clock.GetUtcNow()));
        await db.SaveChangesAsync(ct);
        return (await StatsAsync([company], ct))[0];
    }

    public async Task<Result<GroupCompanyDto>> SetCompanyActiveAsync(Guid companyId, bool active, CancellationToken ct)
    {
        if (await AuthorizeAsync(ct) is not { } group)
        {
            return Forbidden;
        }

        var company = await db.Tenants.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == companyId && t.ParentTenantId == group.Id, ct);
        if (company is null)
        {
            return CompanyNotFound;
        }

        var now = clock.GetUtcNow();
        if (company.IsActive != active)
        {
            if (active)
            {
                company.Activate();
            }
            else
            {
                company.Suspend(now);

                // Se cierran las sesiones abiertas de esa empresa (los tokens de acceso vigentes expiran en minutos).
                var userIds = db.Users.Where(u => u.TenantId == companyId).Select(u => u.Id);
                foreach (var session in await db.RefreshTokens.Where(t => userIds.Contains(t.UserId) && t.RevokedAtUtc == null).ToListAsync(ct))
                {
                    session.RevokedAtUtc = now;
                }
            }

            await db.AllowCrossTenantWritesAsync(ct);
            db.AuditEntries.Add(Audit(group.Id, active ? "CompanyActivated" : "CompanySuspended", company.Name, company.Id, now));
            await db.SaveChangesAsync(ct);
        }

        return (await StatsAsync([company], ct))[0];
    }

    /// <summary>Indicadores por empresa: el "hoy" de cada una se cuenta en su propia zona horaria.</summary>
    private async Task<List<GroupCompanyDto>> StatsAsync(IReadOnlyList<Tenant> companies, CancellationToken ct)
    {
        var ids = companies.Select(c => c.Id).ToList();
        var now = clock.GetUtcNow();
        var since = now.AddDays(-7);
        var todayOf = companies.ToDictionary(c => c.Id, c => c.LocalToday(now));
        var minDay = todayOf.Values.DefaultIfEmpty(DateOnly.FromDateTime(now.UtcDateTime)).Min();
        var maxDay = todayOf.Values.DefaultIfEmpty(DateOnly.FromDateTime(now.UtcDateTime)).Max();

        var employees = await db.Employees.IgnoreQueryFilters().AsNoTracking()
            .Where(e => ids.Contains(e.TenantId) && e.IsActive)
            .GroupBy(e => e.TenantId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var sites = await db.WorkSites.IgnoreQueryFilters().AsNoTracking()
            .Where(s => ids.Contains(s.TenantId))
            .GroupBy(s => s.TenantId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var events = await db.AccessEvents.IgnoreQueryFilters().AsNoTracking()
            .Where(e => ids.Contains(e.TenantId) && e.OccurredAtUtc >= since)
            .GroupBy(e => e.TenantId).Select(g => new { g.Key, Count = g.Count(), Last = g.Max(e => e.OccurredAtUtc) })
            .ToDictionaryAsync(x => x.Key, ct);
        var lastEver = await db.AccessEvents.IgnoreQueryFilters().AsNoTracking()
            .Where(e => ids.Contains(e.TenantId))
            .GroupBy(e => e.TenantId).Select(g => new { g.Key, Last = g.Max(e => e.OccurredAtUtc) })
            .ToDictionaryAsync(x => x.Key, x => x.Last, ct);
        var pending = await db.Incidences.IgnoreQueryFilters().AsNoTracking()
            .Where(i => ids.Contains(i.TenantId) && i.Status == IncidenceStatus.Pending)
            .GroupBy(i => i.TenantId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var days = await db.AttendanceDays.IgnoreQueryFilters().AsNoTracking()
            .Where(d => ids.Contains(d.TenantId) && d.Date >= minDay && d.Date <= maxDay)
            .Select(d => new { d.TenantId, d.Date, d.Status })
            .ToListAsync(ct);

        return companies.Select(c =>
        {
            var today = days.Where(d => d.TenantId == c.Id && d.Date == todayOf[c.Id]).ToList();
            return new GroupCompanyDto(
                c.Id,
                c.Name,
                c.LegalName,
                c.Rfc,
                c.TimeZoneId,
                c.IsActive,
                c.PrimaryColor,
                c.AccentColor,
                c.HasLogo,
                employees.GetValueOrDefault(c.Id),
                sites.GetValueOrDefault(c.Id),
                today.Count(d => d.Status == AttendanceStatus.OnTime),
                today.Count(d => d.Status == AttendanceStatus.Late),
                today.Count(d => d.Status == AttendanceStatus.Absent),
                today.Count(d => d.Status == AttendanceStatus.Pending),
                events.TryGetValue(c.Id, out var e) ? e.Count : 0,
                pending.GetValueOrDefault(c.Id),
                lastEver.TryGetValue(c.Id, out var last) ? last : null,
                c.CreatedAtUtc);
        }).ToList();
    }

    private AuditEntry Audit(Guid tenantId, string action, string? details, Guid companyId, DateTimeOffset now) =>
        AuditEntry.Create(tenantId, currentUser.UserId, action, "Tenant", companyId.ToString(), details, currentUser.IpAddress, now);
}
