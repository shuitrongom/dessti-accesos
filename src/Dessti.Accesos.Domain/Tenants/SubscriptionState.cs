namespace Dessti.Accesos.Domain.Tenants;

/// <summary>Situación de la suscripción de una empresa en una fecha dada.</summary>
public enum SubscriptionState
{
    /// <summary>Sin fecha de vencimiento: la empresa no está sujeta a suscripción.</summary>
    Unlimited = 0,

    /// <summary>Vigente.</summary>
    Active = 1,

    /// <summary>Venció hace pocos días: todavía puede entrar mientras se valida el pago.</summary>
    Grace = 2,

    /// <summary>Venció y terminó la tolerancia: nadie de la empresa puede entrar.</summary>
    Expired = 3,
}
