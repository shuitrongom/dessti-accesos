using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Tenants;

public enum PaymentMethod
{
    Transfer = 1,
    Cash = 2,
    Card = 3,
    Check = 4,
    Other = 5,
}

/// <summary>
/// Pago recibido de una empresa. Es un registro contable: no se edita ni se borra; si se capturó mal se anula
/// (queda en el historial con el motivo) y se registra de nuevo.
/// </summary>
public sealed class TenantPayment : Entity
{
    public const int MaxReferenceLength = 100;
    public const int MaxNotesLength = 300;

    private TenantPayment()
    {
    }

    public Guid TenantId { get; private set; }
    public decimal Amount { get; private set; }
    public DateOnly PaidOn { get; private set; }
    public PaymentMethod Method { get; private set; }
    public string? Reference { get; private set; }
    public string? Notes { get; private set; }
    public Guid? RecordedByUserId { get; private set; }
    public DateTimeOffset RecordedAtUtc { get; private set; }
    public DateTimeOffset? VoidedAtUtc { get; private set; }
    public Guid? VoidedByUserId { get; private set; }
    public string? VoidReason { get; private set; }

    public bool IsVoided => VoidedAtUtc is not null;

    public static Result<TenantPayment> Create(
        Guid tenantId,
        decimal amount,
        DateOnly paidOn,
        PaymentMethod method,
        string? reference,
        string? notes,
        Guid? recordedByUserId,
        DateTimeOffset nowUtc)
    {
        if (amount <= 0 || amount > Tenant.MaxBillingAmount || decimal.Round(amount, 2) != amount)
        {
            return new Error("payment.amount_invalid", $"El monto debe ser mayor a cero, hasta {Tenant.MaxBillingAmount:N0} y con máximo dos decimales.");
        }

        var today = DateOnly.FromDateTime(nowUtc.UtcDateTime);
        if (paidOn > today.AddDays(1) || paidOn < today.AddYears(-10))
        {
            return new Error("payment.date_invalid", "La fecha del pago no puede ser futura ni de hace más de 10 años.");
        }

        if (!Enum.IsDefined(method))
        {
            return new Error("payment.method_invalid", "La forma de pago no es válida.");
        }

        if (reference is { Length: > MaxReferenceLength } || notes is { Length: > MaxNotesLength })
        {
            return new Error("payment.text_too_long", $"La referencia admite {MaxReferenceLength} caracteres y las notas {MaxNotesLength}.");
        }

        return new TenantPayment
        {
            TenantId = tenantId,
            Amount = amount,
            PaidOn = paidOn,
            Method = method,
            Reference = Clean(reference),
            Notes = Clean(notes),
            RecordedByUserId = recordedByUserId,
            RecordedAtUtc = nowUtc,
        };
    }

    public Result Void(string reason, Guid? userId, DateTimeOffset nowUtc)
    {
        if (IsVoided)
        {
            return Error.Conflict("payment.already_voided", "El pago ya estaba anulado.");
        }

        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > MaxNotesLength)
        {
            return new Error("payment.void_reason_required", $"Escribe el motivo de la anulación (máximo {MaxNotesLength} caracteres).");
        }

        VoidedAtUtc = nowUtc;
        VoidedByUserId = userId;
        VoidReason = reason.Trim();
        return Result.Success();
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>
/// Cargo adicional a la suscripción, con su concepto (por ejemplo, la venta o implementación del sistema). Suma a lo
/// que la cuenta debe. Igual que un pago, no se edita ni se borra: se anula con motivo.
/// </summary>
public sealed class TenantCharge : Entity
{
    public const int MaxConceptLength = 150;

    private TenantCharge()
    {
    }

    public Guid TenantId { get; private set; }
    public string Concept { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public DateOnly ChargedOn { get; private set; }
    public Guid? RecordedByUserId { get; private set; }
    public DateTimeOffset RecordedAtUtc { get; private set; }
    public DateTimeOffset? VoidedAtUtc { get; private set; }
    public Guid? VoidedByUserId { get; private set; }
    public string? VoidReason { get; private set; }

    public bool IsVoided => VoidedAtUtc is not null;

    public static Result<TenantCharge> Create(Guid tenantId, string concept, decimal amount, DateOnly chargedOn, Guid? recordedByUserId, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(concept) || concept.Trim().Length > MaxConceptLength)
        {
            return new Error("charge.concept_required", $"Escribe el concepto del cargo (máximo {MaxConceptLength} caracteres).");
        }

        if (amount <= 0 || amount > Tenant.MaxBillingAmount || decimal.Round(amount, 2) != amount)
        {
            return new Error("charge.amount_invalid", $"El monto debe ser mayor a cero, hasta {Tenant.MaxBillingAmount:N0} y con máximo dos decimales.");
        }

        var today = DateOnly.FromDateTime(nowUtc.UtcDateTime);
        if (chargedOn > today.AddYears(1) || chargedOn < today.AddYears(-10))
        {
            return new Error("charge.date_invalid", "La fecha del cargo debe estar entre hace 10 años y dentro de un año.");
        }

        return new TenantCharge
        {
            TenantId = tenantId,
            Concept = concept.Trim(),
            Amount = amount,
            ChargedOn = chargedOn,
            RecordedByUserId = recordedByUserId,
            RecordedAtUtc = nowUtc,
        };
    }

    public Result Void(string reason, Guid? userId, DateTimeOffset nowUtc)
    {
        if (IsVoided)
        {
            return Error.Conflict("charge.already_voided", "El cargo ya estaba anulado.");
        }

        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > TenantPayment.MaxNotesLength)
        {
            return new Error("charge.void_reason_required", $"Escribe el motivo de la anulación (máximo {TenantPayment.MaxNotesLength} caracteres).");
        }

        VoidedAtUtc = nowUtc;
        VoidedByUserId = userId;
        VoidReason = reason.Trim();
        return Result.Success();
    }
}

/// <summary>Cobro que correspondía según el esquema vigente en esa fecha.</summary>
/// <param name="Units">Grupo: empresas cobradas en esa fecha (el monto ya es unidades × precio). Empresa independiente: 1.</param>
/// <param name="UnitPrice">Precio por empresa en un grupo; igual al monto en una empresa independiente.</param>
public sealed record ExpectedCharge(DateOnly Date, decimal Amount, BillingCycle Cycle, int Units = 1, decimal UnitPrice = 0);

/// <summary>Vigencia de una empresa de un grupo, para saber cuáles se cobran en cada fecha de corte.</summary>
/// <param name="SuspendedOn">Fecha en que se suspendió (si sigue suspendida); desde ese corte ya no se cobra.</param>
public sealed record CompanyLifetime(DateOnly CreatedOn, DateOnly? SuspendedOn)
{
    /// <summary>Se cobra en el corte si ya existía ese día y no estaba suspendida.</summary>
    public bool BillableOn(DateOnly date) => CreatedOn <= date && (SuspendedOn is not { } s || s > date);
}

/// <summary>Estado de cuenta: lo que tocaba cobrar hasta la fecha contra lo pagado.</summary>
/// <param name="Expected">Suscripción más cargos adicionales vigentes con fecha hasta el corte.</param>
public sealed record AccountStatement(IReadOnlyList<ExpectedCharge> Charges, decimal Expected, decimal Paid)
{
    /// <summary>Positivo: lo que se debe. Negativo: saldo a favor de la empresa.</summary>
    public decimal Balance => Expected - Paid;
}

public static class BillingLedger
{
    /// <summary>
    /// Cobros que correspondían hasta <paramref name="asOf"/> (inclusive), respetando cada cambio de esquema:
    /// cada esquema rige desde su fecha hasta la del siguiente. Si dos cambios rigen el mismo día, gana el más reciente.
    /// </summary>
    /// <param name="companies">Grupo: sus empresas. En cada fecha de corte se cobran las que existían y no estaban suspendidas.</param>
    public static IReadOnlyList<ExpectedCharge> ExpectedCharges(IEnumerable<BillingChange> history, Tenant tenant, DateOnly asOf, IReadOnlyCollection<CompanyLifetime>? companies = null)
    {
        var segments = history
            .Select(c => (Start: c.EffectiveFrom, Cycle: c.NewCycle, Amount: c.NewAmount, c.ChangedAtUtc))
            .GroupBy(s => s.Start)
            .Select(g => g.OrderBy(s => s.ChangedAtUtc).Last())
            .OrderBy(s => s.Start)
            .ToList();

        // Empresas anteriores al historial de cobro: el esquema vigente desde su fecha de inicio.
        if (segments.Count == 0)
        {
            segments.Add((tenant.BillingStartDate, tenant.BillingCycle, tenant.BillingAmount, tenant.CreatedAtUtc));
        }

        var charges = new List<ExpectedCharge>();
        var end = asOf.AddDays(1);
        for (var i = 0; i < segments.Count; i++)
        {
            var (start, cycle, amount, _) = segments[i];
            var segmentEnd = i + 1 < segments.Count ? segments[i + 1].Start : end;
            if (segmentEnd > end)
            {
                segmentEnd = end;
            }

            if (amount <= 0)
            {
                continue;
            }

            foreach (var date in BillingCycles.ChargesBetween(cycle, start, start, segmentEnd))
            {
                var units = tenant.IsGroup ? companies?.Count(c => c.BillableOn(date)) ?? 0 : 1;
                var total = tenant.ChargeAmount(amount, units);
                if (total > 0)
                {
                    charges.Add(new ExpectedCharge(date, total, cycle, units, amount));
                }
            }
        }

        return charges;
    }

    public static AccountStatement Statement(
        IEnumerable<BillingChange> history,
        IEnumerable<TenantPayment> payments,
        Tenant tenant,
        DateOnly asOf,
        IReadOnlyCollection<CompanyLifetime>? companies = null,
        IEnumerable<TenantCharge>? extraCharges = null)
    {
        var charges = ExpectedCharges(history, tenant, asOf, companies);
        // Los cargos adicionales cuentan desde su fecha; los anulados no cuentan.
        var extra = extraCharges?.Where(c => !c.IsVoided && c.ChargedOn <= asOf).Sum(c => c.Amount) ?? 0m;
        // Todo pago vigente cuenta, aunque se haya registrado por adelantado.
        var paid = payments.Where(p => !p.IsVoided).Sum(p => p.Amount);
        return new AccountStatement(charges, charges.Sum(c => c.Amount) + extra, paid);
    }
}
