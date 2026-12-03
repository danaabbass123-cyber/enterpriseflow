using EnterpriseFlow.Api.Common;
using EnterpriseFlow.Application.Auth;

namespace EnterpriseFlow.Api.Endpoints;

public static class AuthEndpoints
{
    private const string RefreshCookie = "ef_refresh";
    private const string RefreshCookiePath = "/api/auth";

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").RequireRateLimiting("auth");

        group.MapPost("/register", async (RegisterRequest request, RegisterUserHandler handler, CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(request, ct);
            return result.IsSuccess
                ? Results.Created($"/api/users/{result.Value!.UserId}", result.Value)
                : result.Error!.ToProblem();
        });

        group.MapPost("/login", async (LoginRequest request, LoginUserHandler handler, HttpContext http, CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(request, ct);
            if (!result.IsSuccess)
                return result.Error!.ToProblem();

            SetRefreshCookie(http, result.Value!);
            return Results.Ok(new { accessToken = result.Value!.AccessToken, expiresAt = result.Value.AccessTokenExpiresAt });
        });

        group.MapPost("/refresh", async (RefreshSessionHandler handler, HttpContext http, CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(http.Request.Cookies[RefreshCookie], ct);
            if (!result.IsSuccess)
            {
                DeleteRefreshCookie(http);
                return result.Error!.ToProblem();
            }

            SetRefreshCookie(http, result.Value!);
            return Results.Ok(new { accessToken = result.Value!.AccessToken, expiresAt = result.Value.AccessTokenExpiresAt });
        });

        group.MapPost("/logout", async (LogoutHandler handler, HttpContext http, CancellationToken ct) =>
        {
            await handler.HandleAsync(http.Request.Cookies[RefreshCookie], ct);
            DeleteRefreshCookie(http);
            return Results.NoContent();
        });

        return app;
    }

    private static void SetRefreshCookie(HttpContext http, AuthTokens tokens) =>
        http.Response.Cookies.Append(RefreshCookie, tokens.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = http.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = RefreshCookiePath,
            Expires = tokens.RefreshTokenExpiresAt
        });

    private static void DeleteRefreshCookie(HttpContext http) =>
        http.Response.Cookies.Delete(RefreshCookie, new CookieOptions { Path = RefreshCookiePath });
}