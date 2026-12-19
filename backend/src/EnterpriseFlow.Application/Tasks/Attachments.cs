using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Tasks;

namespace EnterpriseFlow.Application.Tasks;

public sealed record AttachmentDto(Guid Id, Guid TaskId, string FileName, string ContentType, long SizeBytes,
    Guid UploadedById, string? UploadedByName, DateTime CreatedAt);

public sealed record AttachmentDownload(Stream Content, string ContentType, string FileName);

// The "socket" for file bytes. Infrastructure plugs in Azure Blob Storage (Azurite locally) or memory (tests).
public interface IFileStorage
{
    Task SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken);
    Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken); // null = no such file
    Task DeleteAsync(string key, CancellationToken cancellationToken);
}

public interface IAttachmentRepository
{
    Task<TaskAttachment?> GetAsync(Guid id, CancellationToken cancellationToken);
    void Add(TaskAttachment attachment);
    void Remove(TaskAttachment attachment);
}

public interface IAttachmentReader
{
    Task<AttachmentDto?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<List<AttachmentDto>> ListForTaskAsync(Guid taskId, CancellationToken cancellationToken);
}

// Rules 2 and 3: what we accept (judged by the FIRST BYTES), and a safe name for display.
public static class FileTypes
{
    public const string AllowedList = "PDF, PNG, JPG, GIF, DOCX, XLSX, PPTX, TXT, CSV";

    private sealed record Kind(string ContentType, string[] Extensions, Func<byte[], bool> Matches);

    private static readonly Kind[] Allowed =
    [
        new("application/pdf", [".pdf"], b => StartsWith(b, "%PDF-"u8)),
        new("image/png", [".png"], b => StartsWith(b, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])),
        new("image/jpeg", [".jpg", ".jpeg"], b => StartsWith(b, [0xFF, 0xD8, 0xFF])),
        new("image/gif", [".gif"], b => StartsWith(b, "GIF87a"u8) || StartsWith(b, "GIF89a"u8)),
        // Word, Excel and PowerPoint files are ZIP archives inside ("PK"). A plain .zip is NOT on the list.
        new("application/vnd.openxmlformats-officedocument.wordprocessingml.document", [".docx"], IsZip),
        new("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", [".xlsx"], IsZip),
        new("application/vnd.openxmlformats-officedocument.presentationml.presentation", [".pptx"], IsZip),
        // Plain text has no magic number: accept it only if it really looks like text.
        new("text/plain", [".txt"], LooksLikeText),
        new("text/csv", [".csv"], LooksLikeText),
    ];

    // The content type to store, or null when the type is not allowed or the bytes don't match the extension.
    public static string? Detect(string fileName, byte[] content)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var kind = Allowed.FirstOrDefault(k => k.Extensions.Contains(extension));
        return kind is not null && kind.Matches(content) ? kind.ContentType : null;
    }

    // Rule 3: only the last part of the name (no folders), no odd characters, limited length.
    public static string SafeFileName(string? fileName)
    {
        var name = Path.GetFileName((fileName ?? string.Empty).Replace('\\', '/'));
        var cleaned = new string(name.Where(c => !char.IsControl(c) && !"\"<>:|?*/\\".Contains(c)).ToArray())
            .Trim().TrimStart('.');
        if (cleaned.Length == 0)
            cleaned = "file";
        if (cleaned.Length > TaskAttachment.MaxFileNameLength)
        {
            var extension = Path.GetExtension(cleaned);
            cleaned = cleaned[..(TaskAttachment.MaxFileNameLength - extension.Length)] + extension;
        }
        return cleaned;
    }

    private static bool StartsWith(byte[] content, ReadOnlySpan<byte> prefix) => content.AsSpan().StartsWith(prefix);

    private static bool IsZip(byte[] content) => StartsWith(content, [0x50, 0x4B, 0x03, 0x04]);

    private static bool LooksLikeText(byte[] content)
    {
        var start = content.AsSpan(0, Math.Min(content.Length, 8192));
        return !start.Contains((byte)0) && !start.StartsWith("MZ"u8); // no NUL bytes, not a Windows program
    }
}

public sealed class AttachmentHandlers(
    ITaskRepository tasks,
    IAttachmentRepository attachments,
    IAttachmentReader reader,
    IFileStorage storage,
    ITenantContext tenant,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork)
{
    private static readonly Error NotFound = new("attachment_not_found", "Attachment not found.", ErrorType.NotFound);
    private static readonly Error TaskNotFound = new("task_not_found", "Task not found.", ErrorType.NotFound);

    private static Error Invalid(string message) =>
        new("validation_failed", "One or more fields are invalid.", ErrorType.Validation,
            new Dictionary<string, string[]> { ["file"] = [message] });

    public async Task<Result<AttachmentDto>> UploadAsync(Guid taskId, string? fileName, Stream? content, CancellationToken ct)
    {
        if (content is null)
            return Result<AttachmentDto>.Failure(Invalid("Choose a file to upload."));

        // The tenant filter applies: another organization's task is simply not found.
        if (await tasks.GetAsync(taskId, ct) is null)
            return Result<AttachmentDto>.Failure(TaskNotFound);

        // Rule 1: read at most 10 MB. One byte more = too big, whatever the browser claimed.
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        long total = 0;
        int read;
        while ((read = await content.ReadAsync(chunk, ct)) > 0)
        {
            total += read;
            if (total > TaskAttachment.MaxSizeBytes)
                return Result<AttachmentDto>.Failure(Invalid("The file is larger than 10 MB."));
            buffer.Write(chunk, 0, read);
        }
        if (total == 0)
            return Result<AttachmentDto>.Failure(Invalid("The file is empty."));

        // Rule 2: the BYTES decide, not the name or the browser.
        var name = FileTypes.SafeFileName(fileName);
        var contentType = FileTypes.Detect(name, buffer.ToArray());
        if (contentType is null)
            return Result<AttachmentDto>.Failure(Invalid(
                $"This type of file is not allowed, or its content does not match its extension. Allowed: {FileTypes.AllowedList}."));

        // Rule 3: a random storage key. Nothing the user typed is part of it.
        var organizationId = tenant.OrganizationId!.Value;
        var key = $"{organizationId}/{Guid.NewGuid():N}";

        // Rule 6: the file first, then the row. If the row can't be saved, remove the file again.
        buffer.Position = 0;
        await storage.SaveAsync(key, buffer, contentType, ct);
        var attachment = TaskAttachment.Create(organizationId, taskId, name, contentType, total, key, currentUser.UserId, DateTime.UtcNow);
        attachments.Add(attachment);
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch
        {
            await storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }

        return Result<AttachmentDto>.Success((await reader.GetAsync(attachment.Id, ct))!);
    }

    public async Task<Result<List<AttachmentDto>>> ListAsync(Guid taskId, CancellationToken ct)
    {
        if (await tasks.GetAsync(taskId, ct) is null)
            return Result<List<AttachmentDto>>.Failure(TaskNotFound);
        return Result<List<AttachmentDto>>.Success(await reader.ListForTaskAsync(taskId, ct));
    }

    public async Task<Result<AttachmentDownload>> DownloadAsync(Guid id, CancellationToken ct)
    {
        // Rule 5: tenant filter first. Another organization's file = not found (404), and storage is never touched.
        var attachment = await attachments.GetAsync(id, ct);
        if (attachment is null || await tasks.GetAsync(attachment.TaskId, ct) is null)
            return Result<AttachmentDownload>.Failure(NotFound);

        var stream = await storage.OpenReadAsync(attachment.StorageKey, ct);
        return stream is null
            ? Result<AttachmentDownload>.Failure(NotFound)
            : Result<AttachmentDownload>.Success(new AttachmentDownload(stream, attachment.ContentType, attachment.FileName));
    }

    // null = deleted; otherwise the reason it was refused.
    public async Task<Error?> DeleteAsync(Guid id, CancellationToken ct)
    {
        var attachment = await attachments.GetAsync(id, ct);
        if (attachment is null)
            return NotFound;

        // Resource rule (Concept 3): the uploader, or someone who manages all tasks.
        if (attachment.UploadedById != currentUser.UserId && !tenant.HasPermission(Permissions.TasksAssign))
            return new Error("forbidden", "Only the person who uploaded this file, or a project manager, can delete it.", ErrorType.Forbidden);

        // Rule 6: the row first (people stop seeing it), then the file.
        // A file left behind is harmless (nobody can reach it); a row whose file is gone is not.
        attachments.Remove(attachment);
        await unitOfWork.SaveChangesAsync(ct);
        try
        {
            await storage.DeleteAsync(attachment.StorageKey, CancellationToken.None);
        }
        catch
        {
            // An orphan file can be cleaned up later; the user's delete already succeeded.
        }
        return null;
    }
}