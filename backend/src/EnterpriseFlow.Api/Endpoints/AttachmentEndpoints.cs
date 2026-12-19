using EnterpriseFlow.Api.Common;
using EnterpriseFlow.Api.Tenancy;
using EnterpriseFlow.Application.Tasks;
using Microsoft.AspNetCore.Mvc;

namespace EnterpriseFlow.Api.Endpoints;

public static class AttachmentEndpoints
{
    // 10 MB of file + room for the multipart wrapping. Anything bigger is refused BEFORE it is read (413).
    private const long MaxRequestBytes = 11 * 1024 * 1024;

    public static IEndpointRouteBuilder MapAttachmentEndpoints(this IEndpointRouteBuilder app)
    {
        // US-19: upload. Form field name: "file".
        app.MapPost("/api/tasks/{taskId:guid}/attachments",
                async (Guid taskId, IFormFile? file, AttachmentHandlers handlers, CancellationToken ct) =>
                {
                    await using var stream = file?.OpenReadStream();
                    var result = await handlers.UploadAsync(taskId, file?.FileName, stream, ct);
                    return result.IsSuccess
                        ? Results.Created($"/api/attachments/{result.Value!.Id}", result.Value)
                        : result.Error!.ToProblem();
                })
            .RequireTenant()
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes))
            // Anti-forgery (CSRF) protects COOKIE-based logins. This API is called with a Bearer token,
            // which a browser never attaches by itself, so CSRF does not apply here.
            .DisableAntiforgery();

        app.MapGet("/api/tasks/{taskId:guid}/attachments",
                async (Guid taskId, AttachmentHandlers handlers, CancellationToken ct) =>
                {
                    var result = await handlers.ListAsync(taskId, ct);
                    return result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
                })
            .RequireTenant();

        // Rule 5: always through the API, streamed, and marked "download, don't run, don't guess".
        app.MapGet("/api/attachments/{id:guid}/download",
                async (Guid id, AttachmentHandlers handlers, HttpContext http, CancellationToken ct) =>
                {
                    var result = await handlers.DownloadAsync(id, ct);
                    if (!result.IsSuccess)
                        return result.Error!.ToProblem();

                    http.Response.Headers["X-Content-Type-Options"] = "nosniff";
                    http.Response.Headers["Content-Security-Policy"] = "default-src 'none'; sandbox";
                    // A file name = Content-Disposition: attachment (a download, never shown as a page).
                    return Results.File(result.Value!.Content, result.Value.ContentType, result.Value.FileName);
                })
            .RequireTenant();

        app.MapDelete("/api/attachments/{id:guid}",
                async (Guid id, AttachmentHandlers handlers, CancellationToken ct) =>
                    await handlers.DeleteAsync(id, ct) is { } error ? error.ToProblem() : Results.NoContent())
            .RequireTenant();

        return app;
    }
}