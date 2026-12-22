namespace EnterpriseFlow.Api.Security;

// Adds safe default headers to every response.
// It never overwrites a header an endpoint already set (e.g. the attachment
// download sets its own Content-Security-Policy: sandbox).
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;

            // Don't guess the file type: trust Content-Type only.
            SetIfMissing(headers, "X-Content-Type-Options", "nosniff");
            // Nobody may show our responses inside a frame (clickjacking).
            SetIfMissing(headers, "X-Frame-Options", "DENY");
            // Never send our URLs to other sites in the Referer header.
            SetIfMissing(headers, "Referrer-Policy", "no-referrer");
            // The API never needs camera, microphone or location.
            SetIfMissing(headers, "Permissions-Policy", "camera=(), microphone=(), geolocation=()");
            // Isolate our window from windows opened by other sites.
            SetIfMissing(headers, "Cross-Origin-Opener-Policy", "same-origin");
            // An API returns data, not pages: allow nothing to load or run.
            SetIfMissing(headers, "Content-Security-Policy", "default-src 'none'; frame-ancestors 'none'");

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