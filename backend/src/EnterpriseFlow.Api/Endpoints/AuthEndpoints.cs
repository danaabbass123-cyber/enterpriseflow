using EnterpriseFlow.Api.Common;
using EnterpriseFlow.Application.Auth;

namespace EnterpriseFlow.Api.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/register", async (RegisterRequest request, RegisterUserHandler handler, CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(request, ct);
            return result.IsSuccess
                ? Results.Created($"/api/users/{result.Value!.UserId}", result.Value)
                : result.Error!.ToProblem();
        });

        group.MapPost("/login", async (LoginRequest request, LoginUserHandler handler, CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(request, ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : result.Error!.ToProblem();
        });

        return app;
    }
}