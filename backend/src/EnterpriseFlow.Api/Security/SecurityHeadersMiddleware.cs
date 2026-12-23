namespace EnterpriseFlow.Api.Security;

// Adds safe default headers to every response.
// It never overwrites a header an endpoint already set (e.g. the attachment
// download sets its own Content-Security-Policy: sandbox).
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    // An API returns data, not pages: allow nothing to load or run.
    private const string ApiPolicy = "default-src 'none'; frame-ancestors 'none'";

    // Day 14: the website (served from wwwroot) may load ONLY its own files.
    // 'unsafe-inline' for styles only: the charts use inline style attributes. No inline scripts allowed.
    private const string PagePolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data: blob:; font-src 'self'; connect-src 'self'; " +
        "object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    public Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;
        var isApi = path.StartsWithSegments("/api") || path.StartsWithSegments("/hubs")
                    || path.StartsWithSegments("/health") || path.StartsWithSegments("/openapi");

        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;

            SetIfMissing(headers, "X-Content-Type-Options", "nosniff");
            SetIfMissing(headers, "X-Frame-Options", "DENY");
            SetIfMissing(headers, "Referrer-Policy", "no-referrer");
            SetIfMissing(headers, "Permissions-Policy", "camera=(), microphone=(), geolocation=()");
            SetIfMissing(headers, "Cross-Origin-Opener-Policy", "same-origin");
            SetIfMissing(headers, "Content-Security-Policy", isApi ? ApiPolicy : PagePolicy);

            return Task.CompletedTask;
        });

        return next(context);
    }

    private static void SetIfMissing(IHeaderDictionary headers, string name, string value)
    {
        if (!headers.ContainsKey(name))
        {
            headers[name] = value;
        }
    }
}