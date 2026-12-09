using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Compliance;
using Microsoft.EntityFrameworkCore;

namespace Dessti.Accesos.Infrastructure.Persistence;

internal sealed class IncidenceRepository(AppDbContext db) : IIncidenceRepository
{
    public Task<Incidence?> GetAsync(Guid id, CancellationToken ct) =>
        db.Incidences.FirstOrDefaultAsync(i => i.Id == id, ct);

    public async Task<PagedResult<Incidence>> ListAsync(IncidenceFilter filter, int page, int pageSize, CancellationToken ct)
    {
        var query = db.Incidences.AsNoTracking().AsQueryable();
        if (filter.EmployeeIds is not null)
        {
            var ids = filter.EmployeeIds.ToList();
            query = query.Where(i => ids.Contains(i.EmployeeId));
        }

        if (filter.Status is { } status)
        {
            query = query.Where(i => i.Status == status);
        }

        if (filter.Type is { } type)
        {
            query = query.Where(i => i.Type == type);
        }

        if (filter.From is { } from)
        {
            query = query.Where(i => i.ToDate >= from);
        }

        if (filter.To is { } to)
        {
            query = query.Where(i => i.FromDate <= to);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(i => i.Status == IncidenceStatus.Pending ? 0 : 1)
            .ThenByDescending(i => i.RequestedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);
        return new PagedResult<Incidence>(items, total, page, pageSize);
    }

    public async Task<IReadOnlyList<Incidence>> ListApprovedAsync(IReadOnlySet<Guid>? employeeIds, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var query = db.Incidences.AsNoTracking().Where(i => i.Status == IncidenceStatus.Approved && i.FromDate <= to && i.ToDate >= from);
        if (employeeIds is not null)
        {
            var ids = employeeIds.ToList();
            query = query.Where(i => ids.Contains(i.EmployeeId));
        }

        return await query.ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Incidence>> ListOpenOverlappingAsync(Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct) =>
        await db.Incidences.AsNoTracking()
            .Where(i => i.EmployeeId == employeeId
                && (i.Status == IncidenceStatus.Pending || i.Status == IncidenceStatus.Approved)
                && i.FromDate <= to && i.ToDate >= from)
            .ToListAsync(ct);

    public Task<int> CountPendingAsync(IReadOnlySet<Guid>? employeeIds, Guid? excludeEmployeeId, CancellationToken ct)
    {
        var query = db.Incidences.AsNoTracking().Where(i => i.Status == IncidenceStatus.Pending);
        if (employeeIds is not null)
        {
            var ids = employeeIds.ToList();
            query = query.Where(i => ids.Contains(i.EmployeeId));
        }

        if (excludeEmployeeId is { } excluded)
        {
            query = query.Where(i => i.EmployeeId != excluded);
        }

        return query.CountAsync(ct);
    }

    public void Add(Incidence incidence) => db.Incidences.Add(incidence);
}

internal sealed class ShiftRepository(AppDbContext db) : IShiftRepository
{
    public async Task<ShiftAssignment?> GetAsync(Guid employeeId, DateOnly date, CancellationToken ct) =>
        db.ShiftAssignments.Local.FirstOrDefault(s => s.EmployeeId == employeeId && s.Date == date
                && db.Entry(s).State is not EntityState.Deleted)
            ?? await db.ShiftAssignments.FirstOrDefaultAsync(s => s.EmployeeId == employeeId && s.Date == date, ct);

    public async Task<IReadOnlyList<ShiftAssignment>> ListAsync(IReadOnlySet<Guid>? employeeIds, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var query = db.ShiftAssignments.AsNoTracking().Where(s => s.Date >= from && s.Date <= to);
        if (employeeIds is not null)
        {
            var ids = employeeIds.ToList();
            query = query.Where(s => ids.Contains(s.EmployeeId));
        }

        return await query.ToListAsync(ct);
    }

    public void Add(ShiftAssignment assignment) => db.ShiftAssignments.Add(assignment);

    public void Remove(ShiftAssignment assignment) => db.ShiftAssignments.Remove(assignment);

    public async Task<IReadOnlyList<ShiftRule>> ListRulesAsync(IReadOnlySet<Guid>? employeeIds, DateOnly from, DateOnly to, CancellationToken ct)
    {
        // Con seguimiento: quien cambia una regla (terminarla, reabrirla) la guarda con SaveChanges.
        var query = db.ShiftRules.Where(r => r.StartDate <= to && (r.EndDate == null || r.EndDate >= from));
        if (employeeIds is not null)
        {
            var ids = employeeIds.ToList();
            query = query.Where(r => ids.Contains(r.EmployeeId));
        }

        return await query.ToListAsync(ct);
    }

    public void AddRule(ShiftRule rule) => db.ShiftRules.Add(rule);

    public void RemoveRule(ShiftRule rule) => db.ShiftRules.Remove(rule);
}

internal sealed class KioskRepository(AppDbContext db) : IKioskRepository
{
    public Task<Kiosk?> GetAsync(Guid id, CancellationToken ct) => db.Kiosks.FirstOrDefaultAsync(k => k.Id == id, ct);

    public async Task<IReadOnlyList<Kiosk>> ListAsync(CancellationToken ct) =>
        await db.Kiosks.AsNoTracking().OrderBy(k => k.Name).ToListAsync(ct);

    public void Add(Kiosk kiosk) => db.Kiosks.Add(kiosk);

    public async Task<IReadOnlyList<AccessEvent>> RecentEventsAsync(Guid kioskId, DateTimeOffset sinceUtc, CancellationToken ct) =>
        await db.AccessEvents.AsNoTracking()
            .Where(e => e.KioskId == kioskId && e.RecordedAtUtc >= sinceUtc)
            .OrderByDescending(e => e.RecordedAtUtc)
            .Take(6)
            .ToListAsync(ct);
}

internal sealed class IntegrityRepository(AppDbContext db) : IIntegrityRepository
{
    public Task<IntegritySeal?> LastSealAsync(CancellationToken ct) =>
        db.IntegritySeals.AsNoTracking().OrderByDescending(s => s.Date).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<IntegritySeal>> ListSealsAsync(DateOnly from, DateOnly to, CancellationToken ct) =>
        await db.IntegritySeals.AsNoTracking().Where(s => s.Date >= from && s.Date <= to).OrderBy(s => s.Date).ToListAsync(ct);

    public Task<IntegritySeal?> SealBeforeAsync(DateOnly date, CancellationToken ct) =>
        db.IntegritySeals.AsNoTracking().Where(s => s.Date < date).OrderByDescending(s => s.Date).FirstOrDefaultAsync(ct);

    public void AddSeal(IntegritySeal seal) => db.IntegritySeals.Add(seal);

    public async Task<IReadOnlyList<AccessEvent>> ListEventsAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct) =>
        await db.AccessEvents.AsNoTracking()
            .Where(e => e.OccurredAtUtc >= startUtc && e.OccurredAtUtc < endUtc)
            .OrderBy(e => e.OccurredAtUtc)
            .ToListAsync(ct);

    public async Task<DateTimeOffset?> FirstEventAtAsync(CancellationToken ct) =>
        await db.AccessEvents.AsNoTracking().OrderBy(e => e.OccurredAtUtc).Select(e => (DateTimeOffset?)e.OccurredAtUtc).FirstOrDefaultAsync(ct);
}

internal sealed class ReminderRepository(AppDbContext db) : IReminderRepository
{
    public Task<bool> WasSentAsync(Guid employeeId, DateOnly date, ReminderKind kind, CancellationToken ct) =>
        db.ReminderLogs.AnyAsync(r => r.EmployeeId == employeeId && r.Date == date && r.Kind == kind, ct);

    public void Add(ReminderLog log) => db.ReminderLogs.Add(log);
}

internal sealed class AuditRepository(AppDbContext db) : IAuditRepository
{
    public async Task<PagedResult<AuditEntryRow>> ListAsync(string? entity, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, int page, int pageSize, CancellationToken ct)
    {
        var query = db.AuditEntries.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(entity))
        {
            query = query.Where(a => a.EntityName == entity);
        }

        if (fromUtc is { } from)
        {
            query = query.Where(a => a.OccurredAtUtc >= from);
        }

        if (toUtc is { } to)
        {
            query = query.Where(a => a.OccurredAtUtc < to);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(a => a.OccurredAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AuditEntryRow(a.Id, a.OccurredAtUtc, a.UserId, a.Action, a.EntityName, a.EntityId ?? string.Empty, a.Details, a.IpAddress))
            .ToListAsync(ct);
        return new PagedResult<AuditEntryRow>(items, total, page, pageSize);
    }
}
