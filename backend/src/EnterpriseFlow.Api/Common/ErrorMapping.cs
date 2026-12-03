using EnterpriseFlow.Application.Common;

namespace EnterpriseFlow.Api.Common;

public static class ErrorMapping
{
    public static IResult ToProblem(this Error error)
    {
        var status = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.TooManyRequests => StatusCodes.Status429TooManyRequests,
            _ => StatusCodes.Status500InternalServerError
        };

        var extensions = new Dictionary<string, object?> { ["code"] = error.Code };

        if (error.FieldErrors is not null)
            return Results.ValidationProblem(
                error.FieldErrors.ToDictionary(kv => kv.Key, kv => kv.Value),
                title: error.Message,
                extensions: extensions);

        return Results.Problem(title: error.Message, statusCode: status, extensions: extensions);
    }
}