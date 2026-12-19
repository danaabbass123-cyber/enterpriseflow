using EnterpriseFlow.Domain.Common;

namespace EnterpriseFlow.Domain.Tasks;

// A file attached to a task (US-19). The BYTES live in blob storage; this row is only the metadata.
public class TaskAttachment : ITenantOwned
{
    public const long MaxSizeBytes = 10 * 1024 * 1024; // 10 MB
    public const int MaxFileNameLength = 255;

    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public Guid TaskId { get; private set; }
    public string FileName { get; private set; } = string.Empty;    // for display only, never used as a storage path
    public string ContentType { get; private set; } = string.Empty; // decided from the BYTES, not from the browser
    public long SizeBytes { get; private set; }
    public string StorageKey { get; private set; } = string.Empty;  // "{organizationId}/{random}": no user input in it
    public Guid UploadedById { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private TaskAttachment() { } // used by EF Core only

    public static TaskAttachment Create(Guid organizationId, Guid taskId, string fileName, string contentType,
        long sizeBytes, string storageKey, Guid uploadedById, DateTime now)
    {
        if (sizeBytes <= 0 || sizeBytes > MaxSizeBytes)
            throw new DomainException("An attachment must be between 1 byte and 10 MB.");

        return new TaskAttachment
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            TaskId = taskId,
            FileName = fileName,
            ContentType = contentType,
            SizeBytes = sizeBytes,
            StorageKey = storageKey,
            UploadedById = uploadedById,
            CreatedAt = now
        };
    }
}