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

/// <summary>Cobro que correspondía según el esquema vigente en esa fecha.</summary>
public sealed record ExpectedCharge(DateOnly Date, decimal Amount, BillingCycle Cycle);

/// <summary>Estado de cuenta: lo que tocaba cobrar hasta la fecha contra lo pagado.</summary>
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
    public static IReadOnlyList<ExpectedCharge> ExpectedCharges(IEnumerable<BillingChange> history, Tenant tenant, DateOnly asOf)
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

            charges.AddRange(BillingCycles.ChargesBetween(cycle, start, start, segmentEnd).Select(d => new ExpectedCharge(d, amount, cycle)));
        }

        return charges;
    }

    public static AccountStatement Statement(IEnumerable<BillingChange> history, IEnumerable<TenantPayment> payments, Tenant tenant, DateOnly asOf)
    {
        var charges = ExpectedCharges(history, tenant, asOf);
        // Todo pago vigente cuenta, aunque se haya registrado por adelantado.
        var paid = payments.Where(p => !p.IsVoided).Sum(p => p.Amount);
        return new AccountStatement(charges, charges.Sum(c => c.Amount), paid);
    }
}
