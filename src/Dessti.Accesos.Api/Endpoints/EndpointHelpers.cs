using Dessti.Accesos.Domain.Common;
using FluentValidation;

namespace Dessti.Accesos.Api.Endpoints;

internal static class EndpointHelpers
{
    public static IResult ToProblem(this Error error) => Results.Problem(
        title: error.Message,
        statusCode: error.Type switch
        {
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.Unavailable => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status400BadRequest,
        },
        extensions: new Dictionary<string, object?> { ["code"] = error.Code });

    public static IResult ToHttp<T>(this Result<T> result, Func<T, IResult>? onSuccess = null) =>
        result.IsSuccess
            ? (onSuccess?.Invoke(result.Value) ?? Results.Ok(result.Value))
            : result.Error!.ToProblem();

    public static IResult ToHttp(this Result result) =>
        result.IsSuccess ? Results.NoContent() : result.Error!.ToProblem();

    /// <summary>Valida el modelo; devuelve null si es válido o la respuesta 400 con el detalle si no.</summary>
    public static async Task<IResult?> CheckAsync<T>(this IValidator<T> validator, T model, CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(model, ct);
        return validation.IsValid ? null : Results.ValidationProblem(validation.ToDictionary());
    }
}
