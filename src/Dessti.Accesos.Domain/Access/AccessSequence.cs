using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Access;

/// <summary>Reglas de secuencia: evita registros incoherentes (por ejemplo, una salida sin entrada).</summary>
public static class AccessSequence
{
    public static Result Validate(AccessKind? lastKindOfDay, AccessKind next)
    {
        var allowed = lastKindOfDay switch
        {
            null => next == AccessKind.CheckIn,
            AccessKind.CheckIn => next is AccessKind.MealStart or AccessKind.CheckOut,
            AccessKind.MealStart => next == AccessKind.MealEnd,
            AccessKind.MealEnd => next == AccessKind.CheckOut,
            AccessKind.CheckOut => false,
            _ => false,
        };

        return allowed
            ? Result.Success()
            : Result.Failure(new Error(
                "access.invalid_sequence",
                $"No se puede registrar '{next}' después de '{lastKindOfDay?.ToString() ?? "ningún registro"}'.",
                ErrorType.Conflict));
    }
}
