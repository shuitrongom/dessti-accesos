using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Tenants;

/// <summary>Periodicidad con la que se cobra a una empresa.</summary>
public enum BillingCycle
{
    Monthly = 1,
    Quarterly = 2,
    Semiannual = 3,
    Annual = 4,

    /// <summary>Pago único: la empresa paga una sola vez.</summary>
    Lifetime = 5,
}

public static class BillingCycles
{
    /// <summary>Meses que cubre cada cobro; null para el pago único.</summary>
    public static int? Months(this BillingCycle cycle) => cycle switch
    {
        BillingCycle.Monthly => 1,
        BillingCycle.Quarterly => 3,
        BillingCycle.Semiannual => 6,
        BillingCycle.Annual => 12,
        BillingCycle.Lifetime => null,
        _ => throw new ArgumentOutOfRangeException(nameof(cycle), cycle, "Periodicidad desconocida."),
    };

    public static bool IsDefined(BillingCycle cycle) => Enum.IsDefined(cycle);

    /// <summary>Monto equivalente por mes. El pago único no es recurrente y equivale a cero.</summary>
    public static decimal MonthlyEquivalent(BillingCycle cycle, decimal amount) =>
        cycle.Months() is { } months ? decimal.Round(amount / months, 2, MidpointRounding.AwayFromZero) : 0m;

    /// <summary>
    /// Fechas de cobro dentro de [from, toExclusive). Cada fecha se calcula desde el inicio
    /// (inicio + k periodos) para no acumular desfases de fin de mes: 31 ene → 28 feb → 31 mar.
    /// </summary>
    public static IEnumerable<DateOnly> ChargesBetween(BillingCycle cycle, DateOnly start, DateOnly from, DateOnly toExclusive)
    {
        if (toExclusive <= from)
        {
            yield break;
        }

        if (cycle.Months() is not { } months)
        {
            if (start >= from && start < toExclusive)
            {
                yield return start;
            }

            yield break;
        }

        var period = 0;
        if (from > start)
        {
            var elapsedMonths = ((from.Year - start.Year) * 12) + from.Month - start.Month;
            period = Math.Max(0, (elapsedMonths / months) - 1);
        }

        while (true)
        {
            var date = start.AddMonths(period * months);
            if (date >= toExclusive)
            {
                yield break;
            }

            if (date >= from)
            {
                yield return date;
            }

            period++;
        }
    }

    /// <summary>Próximo cobro en o después de la fecha dada; null si no habrá más cobros.</summary>
    public static DateOnly? NextCharge(BillingCycle cycle, DateOnly start, DateOnly from)
    {
        // Ventana amplia que cubre al menos un periodo anual.
        foreach (var date in ChargesBetween(cycle, start, from, from.AddMonths(13)))
        {
            return date;
        }

        return null;
    }
}

/// <summary>Registro inmutable de cada cambio en el esquema de cobro de una empresa.</summary>
public sealed class BillingChange : Entity
{
    private BillingChange()
    {
    }

    public Guid TenantId { get; private set; }
    public BillingCycle? PreviousCycle { get; private set; }
    public decimal? PreviousAmount { get; private set; }
    public BillingCycle NewCycle { get; private set; }
    public decimal NewAmount { get; private set; }
    public DateOnly EffectiveFrom { get; private set; }
    public string? Reason { get; private set; }
    public Guid? ChangedByUserId { get; private set; }
    public DateTimeOffset ChangedAtUtc { get; private set; }

    internal static BillingChange Create(
        Guid tenantId,
        BillingCycle? previousCycle,
        decimal? previousAmount,
        BillingCycle newCycle,
        decimal newAmount,
        DateOnly effectiveFrom,
        string? reason,
        Guid? changedByUserId,
        DateTimeOffset nowUtc) => new()
        {
            TenantId = tenantId,
            PreviousCycle = previousCycle,
            PreviousAmount = previousAmount,
            NewCycle = newCycle,
            NewAmount = newAmount,
            EffectiveFrom = effectiveFrom,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            ChangedByUserId = changedByUserId,
            ChangedAtUtc = nowUtc,
        };
}
