using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Compliance;
using Dessti.Accesos.Domain.Services;

namespace Dessti.Accesos.Application.Compliance;

public enum IntegrityStatus
{
    /// <summary>Todo coincide.</summary>
    Verified,

    /// <summary>Sin alteraciones, pero hay días aún sin sellar o registros anteriores a las firmas.</summary>
    Partial,

    /// <summary>Se detectó al menos una alteración.</summary>
    Tampered,
}

public sealed record IntegrityIssueDto(string Code, string Message, DateOnly? Date, Guid? AccessEventId);

/// <param name="AddedAfterSeal">Registros con fecha de un día ya sellado pero guardados después (correcciones aprobadas o cargas).</param>
public sealed record IntegrityReportDto(
    DateOnly From,
    DateOnly To,
    IntegrityStatus Status,
    int EventsChecked,
    int SignatureFailures,
    int WithoutSignature,
    int SealedDays,
    int UnsealedDays,
    int BrokenSeals,
    bool ChainIntact,
    int AddedAfterSeal,
    string? LastDigest,
    DateTimeOffset VerifiedAtUtc,
    IReadOnlyList<IntegrityIssueDto> Issues);

/// <summary>
/// Integridad del registro de jornada:
///   • Cada registro se firma con HMAC-SHA256 al guardarse (la llave no está en la base).
///   • Cada día ya cerrado se sella con una huella SHA-256 encadenada a la del día anterior.
///   • La verificación recalcula firmas, sellos y cadena: cualquier alteración, borrado o inserción con fecha pasada
///     hecha directamente en la base queda en evidencia.
/// </summary>
public sealed class IntegrityService(
    IIntegrityRepository integrity,
    ITenantRepository tenants,
    IIntegritySigner signer,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>Un día se sella dos días después (deja terminar los turnos nocturnos y las correcciones del día).</summary>
    public const int SealDelayDays = 2;

    /// <summary>Días máximos que se sellan por ejecución (para recuperarse por partes si el proceso estuvo detenido).</summary>
    public const int MaxDaysPerRun = 400;

    public const int MaxRangeDays = 3660;
    private const int MaxIssues = 100;

    /// <summary>Sella los días pendientes de la empresa activa. Lo llama el proceso de cierre diario.</summary>
    public async Task<int> SealPendingDaysAsync(Guid tenantId, CancellationToken ct)
    {
        var tenant = await tenants.GetAsync(tenantId, ct);
        if (tenant is null)
        {
            return 0;
        }

        var tz = TimeZoneInfo.FindSystemTimeZoneById(tenant.TimeZoneId);
        var now = clock.GetUtcNow();
        var lastSealable = LocalDay.Of(now, tz).AddDays(-SealDelayDays);

        var last = await integrity.LastSealAsync(ct);
        DateOnly next;
        if (last is not null)
        {
            next = last.Date.AddDays(1);
        }
        else if (await integrity.FirstEventAtAsync(ct) is { } first)
        {
            next = LocalDay.Of(first, tz);
        }
        else
        {
            return 0;
        }

        var previous = last?.Digest ?? IntegritySeal.Genesis;
        var sealedDays = 0;
        for (var date = next; date <= lastSealable && sealedDays < MaxDaysPerRun; date = date.AddDays(1))
        {
            var (startUtc, endUtc) = LocalDay.BoundsUtc(date, tz);
            var events = await integrity.ListEventsAsync(startUtc, endUtc, ct);
            var seal = IntegritySeal.Create(tenant.Id, date, events.Select(e => e.Fingerprint()).ToList(), previous, now);
            integrity.AddSeal(seal);
            previous = seal.Digest;
            sealedDays++;
        }

        if (sealedDays > 0)
        {
            await unitOfWork.SaveChangesAsync(ct);
        }

        return sealedDays;
    }

    public async Task<Result<IntegrityReportDto>> VerifyAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (to < from)
        {
            return new Error("integrity.invalid_range", "La fecha final no puede ser anterior a la inicial.");
        }

        if (to.DayNumber - from.DayNumber > MaxRangeDays)
        {
            return new Error("integrity.range_too_large", "El rango máximo es de 10 años.");
        }

        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        if (tenant is null)
        {
            return Error.NotFound("tenant.not_found", "La empresa no existe.");
        }

        var tz = TimeZoneInfo.FindSystemTimeZoneById(tenant.TimeZoneId);
        var issues = new List<IntegrityIssueDto>();
        void Issue(string code, string message, DateOnly? date = null, Guid? eventId = null)
        {
            if (issues.Count < MaxIssues)
            {
                issues.Add(new IntegrityIssueDto(code, message, date, eventId));
            }
        }

        var (startUtc, _) = LocalDay.BoundsUtc(from, tz);
        var (_, endUtc) = LocalDay.BoundsUtc(to, tz);
        var events = await integrity.ListEventsAsync(startUtc, endUtc, ct);

        // 1) Firma de cada registro.
        var signatureFailures = 0;
        var unsigned = 0;
        foreach (var e in events)
        {
            if (e.Signature is null)
            {
                unsigned++;
                continue;
            }

            if (!signer.Verify(e.CanonicalContent(), e.Signature))
            {
                signatureFailures++;
                Issue("event.signature", "El contenido de un registro no coincide con su firma: fue alterado en la base.", LocalDay.Of(e.OccurredAtUtc, tz), e.Id);
            }
        }

        // 2) Sellos diarios y continuidad de la cadena.
        var seals = (await integrity.ListSealsAsync(from, to, ct)).OrderBy(s => s.Date).ToList();
        var byDate = events.GroupBy(e => LocalDay.Of(e.OccurredAtUtc, tz)).ToDictionary(g => g.Key, g => g.ToList());
        var broken = 0;
        var addedAfter = 0;
        var chainIntact = true;
        var previous = (await integrity.SealBeforeAsync(from, ct))?.Digest;

        foreach (var seal in seals)
        {
            if (previous is not null && !string.Equals(seal.PreviousDigest, previous, StringComparison.Ordinal))
            {
                chainIntact = false;
                Issue("seal.chain", "La cadena de sellos está rota: falta o se alteró un sello anterior.", seal.Date);
            }

            var dayEvents = byDate.GetValueOrDefault(seal.Date) ?? [];
            var sealedEvents = dayEvents.Where(e => e.RecordedAtUtc <= seal.SealedAtUtc).ToList();
            var later = dayEvents.Count - sealedEvents.Count;
            addedAfter += later;
            foreach (var e in dayEvents.Where(e => e.RecordedAtUtc > seal.SealedAtUtc && e.Source is not (AccessSource.Correction or AccessSource.Import)))
            {
                Issue("seal.late_insert", "Hay un registro con fecha de un día ya sellado que no proviene de una corrección aprobada ni de una carga masiva.", seal.Date, e.Id);
            }

            if (!seal.Matches(sealedEvents.Select(e => e.Fingerprint()).ToList()))
            {
                broken++;
                Issue(
                    "seal.mismatch",
                    sealedEvents.Count < seal.EventCount
                        ? $"Faltan registros del día: el sello cubre {seal.EventCount} y hoy hay {sealedEvents.Count}."
                        : "Los registros del día no coinciden con su sello: se alteraron o agregaron directamente en la base.",
                    seal.Date);
            }

            previous = seal.Digest;
        }

        var totalDays = to.DayNumber - from.DayNumber + 1;
        var unsealed = Math.Max(0, totalDays - seals.Count);
        var tampered = signatureFailures > 0 || broken > 0 || !chainIntact || issues.Any(i => i.Code == "seal.late_insert");

        return new IntegrityReportDto(
            from,
            to,
            tampered ? IntegrityStatus.Tampered : unsealed > 0 || unsigned > 0 ? IntegrityStatus.Partial : IntegrityStatus.Verified,
            events.Count,
            signatureFailures,
            unsigned,
            seals.Count,
            unsealed,
            broken,
            chainIntact,
            addedAfter,
            seals.LastOrDefault()?.Digest,
            clock.GetUtcNow(),
            issues);
    }
}
